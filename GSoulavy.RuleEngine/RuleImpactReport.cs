using System.Collections.Generic;

namespace GSoulavy.RuleEngine
{
   /// <summary>One detailed evaluation per fact, in input order.</summary>
   public sealed class RuleSimulationResult
   {
      public string Name { get; }
      public string Version { get; }
      public IReadOnlyList<RuleGroupResult> Results { get; }
      public int TotalCount => Results.Count;
      public int PassedCount { get; }
      public int FailedCount { get; }
      public int ErrorCount { get; }
      public int NoMatchingRulesCount { get; }
      /// <summary>Fraction of all inputs that passed, including technical errors in the denominator.</summary>
      public double PassRate => TotalCount == 0 ? 0 : (double)PassedCount / TotalCount;

      internal RuleSimulationResult(string name, string version, List<RuleGroupResult> results)
      {
         Name = name;
         Version = version;
         Results = results.AsReadOnly();
         foreach (var result in results)
         {
            switch (result.Status)
            {
               case ValidationStatus.Passed: PassedCount++; break;
               case ValidationStatus.Failed: FailedCount++; break;
               case ValidationStatus.Error: ErrorCount++; break;
               case ValidationStatus.NoMatchingRules: NoMatchingRulesCount++; break;
            }
         }
      }
   }

   public sealed class RuleStatusChange
   {
      public int Index { get; }
      public RuleGroupResult Current { get; }
      public RuleGroupResult Proposed { get; }

      internal RuleStatusChange(int index, RuleGroupResult current, RuleGroupResult proposed)
      {
         Index = index;
         Current = current;
         Proposed = proposed;
      }
   }

   /// <summary>All status transitions, with pass/fail changes counted separately from technical outcomes.</summary>
   public sealed class RuleImpactReport
   {
      public RuleSimulationResult Current { get; }
      public RuleSimulationResult Proposed { get; }
      public IReadOnlyList<RuleStatusChange> Changes { get; }
      public int NewlyPassedCount { get; }
      public int NewlyFailedCount { get; }
      public int ChangedDecisionCount => NewlyPassedCount + NewlyFailedCount;
      public double PassRateDelta => Proposed.PassRate - Current.PassRate;

      internal RuleImpactReport(RuleSimulationResult current, RuleSimulationResult proposed)
      {
         Current = current;
         Proposed = proposed;
         var changes = new List<RuleStatusChange>();
         for (var i = 0; i < current.TotalCount; i++)
         {
            var before = current.Results[i];
            var after = proposed.Results[i];
            if (before.Status == after.Status)
               continue;
            changes.Add(new RuleStatusChange(i, before, after));
            if (before.Status == ValidationStatus.Passed && after.Status == ValidationStatus.Failed)
               NewlyFailedCount++;
            if (before.Status == ValidationStatus.Failed && after.Status == ValidationStatus.Passed)
               NewlyPassedCount++;
         }
         Changes = changes.AsReadOnly();
      }
   }
}
