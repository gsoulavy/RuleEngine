using System;
using System.Collections.Generic;

namespace GSoulavy.RuleEngine
{
   public static class RuleSet
   {
      public static RuleSetBuilder<T> For<T>(IRuleGroupEngine? engine = null) => new RuleSetBuilder<T>(engine);
   }

   /// <summary>An immutable definition bound to a fact type and an evaluation engine.</summary>
   public sealed class RuleSet<T>
   {
      private readonly IRuleGroupEngine _engine;
      public RuleGroup Root { get; }

      public RuleSet(RuleGroup root, IRuleGroupEngine? engine = null)
      {
         Root = root ?? throw new ArgumentNullException(nameof(root));
         _engine = engine ?? new Kernel();
      }

      public bool Validate(T fact, object? parameters = null) => _engine.ValidateGroup(fact, Root, parameters);

      public RuleGroupResult ValidateDetailed(T fact, object? parameters = null)
         => _engine.ValidateGroupDetailed(fact, Root, parameters);

      public RuleGroupResult Check(object? parameters = null) => _engine.CheckGroup<T>(Root, parameters);
   }

   /// <summary>Configure a rule at a time. Build snapshots the definitions for concurrent evaluation.</summary>
   public sealed class RuleSetBuilder<T>
   {
      private sealed class Draft : Rule, IRuleState
      {
         public bool IsEnabled { get; set; } = true;
         public Func<T, bool>? Predicate { get; set; }
      }

      private readonly List<RuleNode> _nodes = new List<RuleNode>();
      private readonly IRuleGroupEngine? _engine;
      private Draft? _current;
      private Draft Current => _current ?? throw new InvalidOperationException("Start a rule with Rule(code).");

      internal RuleSetBuilder(IRuleGroupEngine? engine)
      {
         _engine = engine;
      }

      public RuleSetBuilder<T> Rule(string code)
      {
         if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("A nonblank rule code is required.", nameof(code));
         FinishRule();
         _current = new Draft {Code = code};
         return this;
      }

      public RuleSetBuilder<T> When(string expression)
      {
         if (string.IsNullOrWhiteSpace(expression))
            throw new ArgumentException("A nonblank expression is required.", nameof(expression));
         SetCondition(expression, null);
         return this;
      }

      public RuleSetBuilder<T> When(Func<T, bool> predicate)
      {
         if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));
         SetCondition(RuleCondition.PredicateLabel, predicate);
         return this;
      }

      public RuleSetBuilder<T> WithMessage(string message)
      {
         Current.FailureMessage = message;
         return this;
      }

      public RuleSetBuilder<T> WithName(string name)
      {
         Current.Name = name;
         return this;
      }

      public RuleSetBuilder<T> WithKey(string key)
      {
         Current.Key = key;
         return this;
      }

      public RuleSetBuilder<T> WithSeverity(RuleSeverity severity)
      {
         Current.Severity = severity;
         return this;
      }

      public RuleSetBuilder<T> Enabled(bool enabled)
      {
         Current.IsEnabled = enabled;
         return this;
      }

      public RuleSetBuilder<T> AddGroup(RuleGroup group)
      {
         if (group == null)
            throw new ArgumentNullException(nameof(group));
         FinishRule();
         _nodes.Add(group);
         return this;
      }

      public RuleSet<T> Build() => new RuleSet<T>(RuleGroup.All(Snapshot()), _engine);
      public RuleSet<T> BuildAny() => new RuleSet<T>(RuleGroup.Any(Snapshot()), _engine);
      public RuleSet<T> BuildAtLeast(int minimum) => new RuleSet<T>(RuleGroup.AtLeast(minimum, Snapshot()), _engine);

      private void SetCondition(string expression, Func<T, bool>? predicate)
      {
         if (Current.Expression.Length != 0)
            throw new InvalidOperationException("A rule can have only one condition.");
         Current.Expression = expression;
         Current.Predicate = predicate;
      }

      private void FinishRule()
      {
         if (_current == null)
            return;
         if (_current.Expression.Length == 0)
            throw new InvalidOperationException($"Rule '{_current.Code}' needs a condition.");
         _nodes.Add(new RuleCondition(_current, _current.Predicate));
         _current = null;
      }

      private RuleNode[] Snapshot()
      {
         FinishRule();
         return _nodes.ToArray();
      }
   }
}
