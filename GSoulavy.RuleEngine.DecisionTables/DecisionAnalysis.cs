using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GSoulavy.RuleEngine.DecisionTables
{
   public enum DecisionIssue
   {
      InvalidExpression, Contradiction, Conflict, Overlap, Duplicate, Unreachable,
      MissingCoverage, UnverifiedCondition, AnalysisLimit
   }

   public sealed class DecisionDiagnostic
   {
      public DecisionIssue Issue { get; }
      public string Message { get; }
      public IReadOnlyList<string> RowIds { get; }
      public bool IsError => Issue == DecisionIssue.InvalidExpression ||
         Issue == DecisionIssue.Contradiction || Issue == DecisionIssue.Conflict;

      internal DecisionDiagnostic(DecisionIssue issue, string message, params string[] ids)
      {
         Issue = issue;
         Message = message;
         RowIds = Array.AsReadOnly(ids);
      }
   }

   public sealed class DecisionAnalysis
   {
      public IReadOnlyList<DecisionDiagnostic> Diagnostics { get; }
      public bool IsValid => !Diagnostics.Any(d => d.IsError);
      public bool IsComplete => !Diagnostics.Any(d => d.Issue == DecisionIssue.UnverifiedCondition ||
         d.Issue == DecisionIssue.AnalysisLimit || d.Issue == DecisionIssue.InvalidExpression);

      internal DecisionAnalysis(List<DecisionDiagnostic> diagnostics) => Diagnostics = diagnostics.AsReadOnly();
   }

   public sealed partial class DecisionTable<TInput, TOutput>
   {
      /// <summary>Check all expressions, then analyze the Cartesian product of enabled column domains.
      /// Never invoke input getters, predicates or expression bodies during analysis.</summary>
      public DecisionAnalysis Analyze(object? parameters = null)
      {
         var issues = new List<DecisionDiagnostic>();
         foreach (var row in Rows)
         {
            if (row.Conditions == null)
               continue;
            var check = _engine.CheckGroup<TInput>(row.Conditions, parameters);
            foreach (var result in check.Results)
               if (result.Error != null)
                  issues.Add(new DecisionDiagnostic(DecisionIssue.InvalidExpression, result.Error.Message, row.Id));
            if (row.IsEnabled)
               issues.Add(new DecisionDiagnostic(DecisionIssue.UnverifiedCondition,
                  "Coverage depends on an expression, predicate or rule group.", row.Id));
         }

         var active = Rows.Where(r => r.IsEnabled).ToArray();
         var cells = active.SelectMany(r => r.Cells).GroupBy(c => c.Column);
         var axes = new List<(DecisionColumn<TInput> Column, object?[] Values)>();
         var count = 1;
         // Bound the work before forming the cross product. A partial scan cannot prove coverage.
         var budget = Math.Min(32768, 1000000 / Math.Max(1, active.Sum(r => (long)r.Cells.Count + 1)));
         foreach (var axis in cells)
         {
            var values = Samples(axis.Key, axis.Select(c => c.Operand).Distinct()).ToArray();
            if (count * (long)values.Length > budget)
            {
               issues.Add(new DecisionDiagnostic(DecisionIssue.AnalysisLimit,
                  "Too many column combinations for exhaustive analysis. Use simulation with representative inputs."));
               return new DecisionAnalysis(issues);
            }
            axes.Add((axis.Key, values));
            count *= values.Length;
         }

         var point = new Dictionary<DecisionColumn<TInput>, object?>();
         var possible = new HashSet<string>();
         var reachable = new HashSet<string>();
         var gap = false;
         var overlap = false;
         var conflict = false;
         var hits = new List<DecisionRow<TInput, TOutput>>();
         for (var i = 0; i < count; i++)
         {
            var index = i;
            foreach (var axis in axes)
            {
               point[axis.Column] = axis.Values[index % axis.Values.Length];
               index /= axis.Values.Length;
            }
            hits.Clear();
            var mayMatch = false;
            foreach (var row in active)
            {
               if (!row.Cells.All(c => c.Matches(point[c.Column])))
                  continue;
               possible.Add(row.Id);
               mayMatch = true;
               if (hits.Count == 0 || HitPolicy != HitPolicy.First)
                  reachable.Add(row.Id);
               if (row.Conditions == null)
                  hits.Add(row);
            }
            if (!mayMatch && !HasDefault)
               gap = true;
            if (hits.Count < 2)
               continue;
            if (!overlap)
            {
               overlap = true;
               issues.Add(new DecisionDiagnostic(DecisionIssue.Overlap, "Rows can match the same input.",
                  hits.Select(r => r.Id).ToArray()));
            }
            if (!conflict && Conflicts(hits))
            {
               conflict = true;
               issues.Add(new DecisionDiagnostic(DecisionIssue.Conflict, $"Rows violate {HitPolicy}.",
                  hits.Select(r => r.Id).ToArray()));
            }
         }
         if (gap)
            issues.Add(new DecisionDiagnostic(DecisionIssue.MissingCoverage, "Some input combinations have no decision."));

         var signatures = new Dictionary<string, string>(StringComparer.Ordinal);
         foreach (var row in active)
         {
            if (!possible.Contains(row.Id))
               issues.Add(new DecisionDiagnostic(DecisionIssue.Contradiction, "No values satisfy these cells.", row.Id));
            else if (!reachable.Contains(row.Id))
               issues.Add(new DecisionDiagnostic(DecisionIssue.Unreachable, "Earlier rows always win.", row.Id));
            if (row.Conditions != null)
               continue;
            // Length prefixes keep delimiters and null distinct from arbitrary string literals.
            var signature = string.Concat(row.Cells.Select(c =>
               $"{c.Column.Name.Length}:{c.Column.Name}{c.Condition?.Length ?? -1}:{c.Condition}")
               .OrderBy(s => s, StringComparer.Ordinal));
            if (signatures.TryGetValue(signature, out var earlier))
               issues.Add(new DecisionDiagnostic(DecisionIssue.Duplicate, "Identical cell conditions.", earlier, row.Id));
            else
               signatures.Add(signature, row.Id);
         }
         return new DecisionAnalysis(issues);
      }

      // Equality tests partition strings into the named literals plus one other value. Numeric comparisons
      // change truth value only at a boundary or its immediate successor in the declared data type.
      private static IEnumerable<object?> Samples(DecisionColumn<TInput> column, IEnumerable<object?> operands)
      {
         if (column.AllowsNull)
            yield return null;
         if (column.Type == "bool")
         {
            yield return false;
            yield return true;
         }
         else if (column.Type == "string")
         {
            foreach (var literal in operands.OfType<string>())
               yield return literal;
            yield return new object(); // unequal to every string literal
         }
         else
         {
            decimal min = column.Type == "int" ? int.MinValue : column.Type == "long" ? long.MinValue : decimal.MinValue;
            decimal max = column.Type == "int" ? int.MaxValue : column.Type == "long" ? long.MaxValue : decimal.MaxValue;
            var points = new SortedSet<decimal> { min };
            foreach (var boundary in operands.OfType<decimal>())
            {
               points.Add(boundary);
               if (boundary < max)
                  points.Add(column.Type == "decimal" ? NextDecimal(boundary) : boundary + 1);
            }
            foreach (var number in points)
               yield return number;
         }
      }

      // Decimal has a 96-bit coefficient and a variable scale. Find the smallest larger
      // representable value, including at scale transitions and just below zero.
      private static decimal NextDecimal(decimal value)
      {
         var bits = decimal.GetBits(value);
         var coefficient = ((BigInteger)(uint)bits[2] << 64) + ((BigInteger)(uint)bits[1] << 32) + (uint)bits[0];
         if (value < 0)
            coefficient = -coefficient;
         var divisor = BigInteger.Pow(10, (bits[3] >> 16) & 255);
         var max = (BigInteger.One << 96) - 1;
         for (byte scale = 28; ; scale--)
         {
            var next = BigInteger.DivRem(coefficient * BigInteger.Pow(10, scale), divisor, out var remainder);
            if (remainder.Sign >= 0)
               next++;
            var magnitude = BigInteger.Abs(next);
            if (magnitude <= max)
               return new decimal((int)(uint)(magnitude & uint.MaxValue),
                  (int)(uint)((magnitude >> 32) & uint.MaxValue), (int)(uint)(magnitude >> 64), next.Sign < 0, scale);
         }
      }
   }
}
