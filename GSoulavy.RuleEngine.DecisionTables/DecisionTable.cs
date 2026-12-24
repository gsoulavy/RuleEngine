using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace GSoulavy.RuleEngine.DecisionTables
{
   public sealed partial class DecisionTable<TInput, TOutput>
   {
      private readonly IRuleGroupEngine _engine;
      private readonly TOutput _fallback;
      private readonly Dictionary<DecisionRow<TInput, TOutput>, int>? _ranks;
      public string Name { get; }
      public string? Version { get; }
      public HitPolicy HitPolicy { get; }
      public Aggregation Aggregation { get; }
      public IReadOnlyList<TOutput> OutputPriority { get; }
      public IReadOnlyList<DecisionColumn<TInput>> Columns { get; }
      public IReadOnlyList<DecisionRow<TInput, TOutput>> Rows { get; }
      public bool HasDefault { get; }
      public TOutput DefaultOutput => HasDefault ? _fallback :
         throw new InvalidOperationException("No default output configured.");

      internal DecisionTable(IRuleGroupEngine engine, string name, string? version, HitPolicy policy,
         Aggregation aggregation, DecisionColumn<TInput>[] columns, DecisionRow<TInput, TOutput>[] rows,
         TOutput[] outputPriority, bool hasDefault, TOutput fallback)
      {
         _engine = engine;
         Name = name;
         Version = version;
         HitPolicy = policy;
         Aggregation = aggregation;
         Columns = Array.AsReadOnly(columns);
         Rows = Array.AsReadOnly(rows);
         OutputPriority = Array.AsReadOnly(outputPriority);
         if (outputPriority.Length > 0)
         {
            _ranks = new Dictionary<DecisionRow<TInput, TOutput>, int>();
            foreach (var row in rows)
            {
               var rank = Array.IndexOf(outputPriority, row.Output);
               if (rank < 0)
                  throw new InvalidOperationException($"Missing output priority for row '{row.Id}'.");
               _ranks.Add(row, rank);
            }
         }
         HasDefault = hasDefault;
         _fallback = fallback;
      }

      public DecisionResult<TOutput> Evaluate(TInput input, object? parameters = null)
         => Run(input, parameters, false);

      /// <summary>Collect timings for visited rows using the same short-circuit semantics as Evaluate.</summary>
      public DecisionResult<TOutput> EvaluateDetailed(TInput input, object? parameters = null)
         => Run(input, parameters, true);

      private DecisionResult<TOutput> Run(TInput input, object? parameters, bool detailed)
      {
         var clock = Stopwatch.StartNew();
         var trace = detailed ? new List<DecisionRowResult>() : null;
         var matches = new List<DecisionRow<TInput, TOutput>>();
         var values = Columns.Count == 0 ? null : new Dictionary<DecisionColumn<TInput>, object?>();
         DecisionResult<TOutput> Finish(DecisionStatus status, TOutput[]? outputs = null, string? message = null)
            => new DecisionResult<TOutput>(Name, Version, HitPolicy, status, outputs ?? Array.Empty<TOutput>(),
               matches.Select(row => row.Id).ToArray(), trace, message, clock.Elapsed);

         bool Test(DecisionRow<TInput, TOutput> row)
         {
            for (var i = 0; i < row.Cells.Count; i++)
            {
               var cell = row.Cells[i];
               if (!values!.TryGetValue(cell.Column, out var value))
               {
                  value = cell.Column.Read(input);
                  values.Add(cell.Column, value);
               }
               if (!cell.Matches(value))
                  return false;
            }
            return row.Conditions == null || _engine.ValidateGroup(input, row.Conditions, parameters);
         }

         foreach (var row in Rows)
         {
            if (!row.IsEnabled)
               continue;
            var start = detailed ? clock.Elapsed : default;
            try
            {
               var hit = Test(row);
               trace?.Add(new DecisionRowResult(row.Id, hit ? DecisionStatus.Matched : DecisionStatus.NoMatch,
                  clock.Elapsed - start));
               if (!hit)
                  continue;
               matches.Add(row);
               if (HitPolicy == HitPolicy.First)
                  break;
            }
            catch (Exception ex) when (Reportable(ex))
            {
               trace?.Add(new DecisionRowResult(row.Id, DecisionStatus.Error, clock.Elapsed - start));
               return Finish(DecisionStatus.Error, message: $"Row '{row.Id}': {ex.GetType().Name}: {ex.Message}");
            }
         }

         if (matches.Count == 0)
            return HasDefault ? Finish(DecisionStatus.Defaulted, new[] {_fallback}) : Finish(DecisionStatus.NoMatch);

         try
         {
            if (Conflicts(matches))
               return Finish(DecisionStatus.Conflict, message: $"Matching rows violate the {HitPolicy} hit policy.");

            switch (HitPolicy)
            {
               case HitPolicy.Priority:
                  return Finish(DecisionStatus.Matched, new[] {matches.OrderBy(Rank).First().Output});
               case HitPolicy.OutputOrder:
                  return Finish(DecisionStatus.Matched, matches.OrderBy(Rank).Select(r => r.Output).ToArray());
               case HitPolicy.Collect when Aggregation != Aggregation.None:
                  return Finish(DecisionStatus.Matched, new[] {Aggregate(matches)});
               case HitPolicy.Collect:
               case HitPolicy.RuleOrder:
                  return Finish(DecisionStatus.Matched, matches.Select(r => r.Output).ToArray());
               default:
                  return Finish(DecisionStatus.Matched, new[] {matches[0].Output});
            }
         }
         catch (Exception ex) when (Reportable(ex))
         {
            return Finish(DecisionStatus.Error, message: $"Output selection: {ex.GetType().Name}: {ex.Message}");
         }
      }

      private int Rank(DecisionRow<TInput, TOutput> row) => _ranks == null ? row.Priority : _ranks[row];

      private static bool Reportable(Exception ex) =>
         !(ex is OperationCanceledException || ex is OutOfMemoryException ||
           ex is StackOverflowException || ex is AccessViolationException);

      private bool Conflicts(IReadOnlyList<DecisionRow<TInput, TOutput>> matches) =>
         matches.Count > 1 && (HitPolicy == HitPolicy.Unique || (HitPolicy == HitPolicy.Any &&
            matches.Skip(1).Any(r => !EqualityComparer<TOutput>.Default.Equals(matches[0].Output, r.Output))));

      private TOutput Aggregate(List<DecisionRow<TInput, TOutput>> matches)
      {
         if (Aggregation == Aggregation.Count)
            return (TOutput)Convert.ChangeType(matches.Count, typeof(TOutput), CultureInfo.InvariantCulture);
         var values = matches.Select(row => row.Output);
         if (Aggregation == Aggregation.Min)
            return values.Min()!;
         if (Aggregation == Aggregation.Max)
            return values.Max()!;

         if (typeof(TOutput) == typeof(int))
            return (TOutput)(object)values.Cast<int>().Sum();
         if (typeof(TOutput) == typeof(long))
            return (TOutput)(object)values.Cast<long>().Sum();
         if (typeof(TOutput) == typeof(decimal))
            return (TOutput)(object)values.Cast<decimal>().Sum();

         var sum = values.Cast<double>().Sum();
         if (double.IsNaN(sum) || double.IsInfinity(sum))
            throw new OverflowException("Sum must be finite.");
         return (TOutput)(object)sum;
      }
   }
}
