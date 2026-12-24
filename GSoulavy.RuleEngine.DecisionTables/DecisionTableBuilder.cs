using System;
using System.Collections.Generic;
using System.Linq;

namespace GSoulavy.RuleEngine.DecisionTables
{
   public enum HitPolicy { Unique, First, Any, Priority, Collect, RuleOrder, OutputOrder }
   public enum Aggregation { None, Sum, Count, Min, Max }

   public static class DecisionTable
   {
      public static DecisionTableBuilder<TInput, TOutput> For<TInput, TOutput>(IRuleGroupEngine? engine = null)
         => new DecisionTableBuilder<TInput, TOutput>(engine ?? new Kernel());
   }

   public sealed class DecisionRow<TInput, TOutput>
   {
      public string Id { get; }
      public int Priority { get; }
      public bool IsEnabled { get; }
      public TOutput Output { get; }
      public IReadOnlyList<DecisionCell<TInput>> Cells { get; }
      public IReadOnlyList<string> Expressions { get; }
      public bool HasCustomConditions { get; }
      internal RuleGroup? Conditions { get; }

      internal DecisionRow(string id, int priority, bool enabled, TOutput output,
         List<DecisionCell<TInput>> cells, List<string> expressions, List<RuleNode> conditions)
      {
         Id = id;
         Priority = priority;
         IsEnabled = enabled;
         Output = output;
         Cells = Array.AsReadOnly(cells.ToArray());
         Expressions = Array.AsReadOnly(expressions.ToArray());
         HasCustomConditions = conditions.Count != expressions.Count;
         Conditions = conditions.Count == 0 ? null : RuleGroup.All(conditions.ToArray());
      }
   }

   /// <summary>A mutable builder. Then closes a row and Build snapshots the completed rows.</summary>
   public sealed class DecisionTableBuilder<TInput, TOutput>
   {
      private readonly IRuleGroupEngine _engine;
      private readonly List<DecisionRow<TInput, TOutput>> _rows = new List<DecisionRow<TInput, TOutput>>();
      private readonly HashSet<string> _ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      private readonly Dictionary<string, DecisionColumn<TInput>> _columns =
         new Dictionary<string, DecisionColumn<TInput>>(StringComparer.OrdinalIgnoreCase);
      private readonly List<DecisionCell<TInput>> _cells = new List<DecisionCell<TInput>>();
      private readonly List<RuleNode> _conditions = new List<RuleNode>();
      private readonly List<string> _expressions = new List<string>();
      private string? _id;
      private int _priority;
      private bool _enabled;
      private string _name = typeof(TInput).Name;
      private string? _version;
      private HitPolicy _policy = HitPolicy.Unique;
      private TOutput[] _outputPriority = Array.Empty<TOutput>();
      private Aggregation _aggregation;
      private bool _hasDefault;
      private TOutput _fallback = default!;

      internal DecisionTableBuilder(IRuleGroupEngine engine) => _engine = engine;

      public DecisionTableBuilder<TInput, TOutput> WithName(string name)
      {
         _name = Required(name, nameof(name));
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> WithVersion(string version)
      {
         _version = Required(version, nameof(version));
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> WithHitPolicy(HitPolicy policy)
      {
         if (!Enum.IsDefined(typeof(HitPolicy), policy))
            throw new ArgumentOutOfRangeException(nameof(policy));
         _policy = policy;
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> WithAggregation(Aggregation aggregation)
      {
         if (!Enum.IsDefined(typeof(Aggregation), aggregation))
            throw new ArgumentOutOfRangeException(nameof(aggregation));
         _aggregation = aggregation;
         return this;
      }

      /// <summary>Rank outcomes from highest to lowest. This takes precedence over row priorities.</summary>
      public DecisionTableBuilder<TInput, TOutput> WithOutputPriority(params TOutput[] outputs)
      {
         if (outputs == null)
            throw new ArgumentNullException(nameof(outputs));
         if (outputs.Length == 0 || outputs.Distinct().Count() != outputs.Length)
            throw new ArgumentException("Supply a nonempty list of distinct outcomes.", nameof(outputs));
         _outputPriority = (TOutput[])outputs.Clone();
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> WithDefault(TOutput output)
      {
         _hasDefault = true;
         _fallback = output;
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> Column(string name, string? type = null)
      {
         var column = GetColumn(name);
         if (type != null && column.Type != type)
            throw new ArgumentException($"Column '{name}' expects type '{column.Type}'.", nameof(type));
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> Row(string id, int priority = 0, bool enabled = true)
      {
         EnsureClosed();
         if (!_ids.Add(Required(id, nameof(id))))
            throw new ArgumentException($"Row '{id}' already exists.", nameof(id));
         _id = id;
         _priority = priority;
         _enabled = enabled;
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> When(string expression)
      {
         EnsureOpen();
         _conditions.Add(Rule.When(expression));
         _expressions.Add(expression);
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> When(Func<TInput, bool> predicate)
      {
         EnsureOpen();
         _conditions.Add(Rule.When(predicate));
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> When(RuleGroup group)
      {
         EnsureOpen();
         _conditions.Add(group ?? throw new ArgumentNullException(nameof(group)));
         return this;
      }

      /// <summary>Test a property against a literal or numeric comparison. Cells run before expression rules.</summary>
      public DecisionTableBuilder<TInput, TOutput> WhenColumn(string name, string? condition)
      {
         EnsureOpen();
         _cells.Add(new DecisionCell<TInput>(GetColumn(name), condition));
         return this;
      }

      public DecisionTableBuilder<TInput, TOutput> Then(TOutput output)
      {
         EnsureOpen();
         _rows.Add(new DecisionRow<TInput, TOutput>(_id!, _priority, _enabled, output, _cells, _expressions, _conditions));
         _id = null;
         _cells.Clear();
         _conditions.Clear();
         _expressions.Clear();
         return this;
      }

      public DecisionTable<TInput, TOutput> Build()
      {
         EnsureClosed();
         if (_rows.Count == 0)
            throw new InvalidOperationException("A decision table requires at least one row.");
         if (_outputPriority.Length > 0 && _policy != HitPolicy.Priority && _policy != HitPolicy.OutputOrder)
            throw new InvalidOperationException("Output priority requires Priority or OutputOrder.");
         if (_aggregation != Aggregation.None)
         {
            if (_policy != HitPolicy.Collect)
               throw new InvalidOperationException("Only Collect supports aggregation.");
            var type = typeof(TOutput);
            if (type != typeof(int) && type != typeof(long) && type != typeof(decimal) && type != typeof(double))
               throw new InvalidOperationException("Aggregation requires int, long, decimal or double outputs.");
         }
         return new DecisionTable<TInput, TOutput>(_engine, _name, _version, _policy, _aggregation,
            _columns.Values.ToArray(), _rows.ToArray(), _outputPriority, _hasDefault, _fallback);
      }

      private DecisionColumn<TInput> GetColumn(string name)
      {
         if (!_columns.TryGetValue(Required(name, nameof(name)), out var column))
         {
            column = new DecisionColumn<TInput>(name);
            _columns.Add(name, column);
         }
         return column;
      }

      private void EnsureOpen()
      {
         if (_id == null)
            throw new InvalidOperationException("Start a row with Row(id).");
      }

      private void EnsureClosed()
      {
         if (_id != null)
            throw new InvalidOperationException($"Row '{_id}' needs an output. Call Then(output).");
      }

      private static string Required(string value, string parameter)
      {
         if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Supply a nonblank value.", parameter);
         return value;
      }
   }
}
