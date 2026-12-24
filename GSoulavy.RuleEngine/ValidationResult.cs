using System;
using System.Collections.Generic;

namespace GSoulavy.RuleEngine
{
   public enum ValidationMode
   {
      Single,
      All,
      Any,
      Check
   }

   public enum ValidationStatus
   {
      NoMatchingRules,
      Passed,
      Failed,
      Error
   }

   /// <summary>An immutable report for one expression or a snapshot of matching registrations.</summary>
   public sealed class ValidationResult
   {
      public ValidationMode Mode { get; }
      public string? Key { get; }
      public ValidationStatus Status { get; }
      public bool IsValid => Status == ValidationStatus.Passed;
      public bool HasErrors => ErrorCount != 0;
      public int MatchedCount => Results.Count;
      public int PassedCount { get; }
      public int FailedCount { get; }
      public int ErrorCount { get; }
      public TimeSpan Elapsed { get; }
      public IReadOnlyList<RuleResult> Results { get; }
      /// <summary>All false predicates, including advisories, in registration order.</summary>
      public IReadOnlyList<RuleResult> Failures { get; }

      internal ValidationResult(ValidationMode mode, string? key, List<RuleResult> results, TimeSpan elapsed)
      {
         Mode = mode;
         Key = key;
         Results = results.AsReadOnly();
         Elapsed = elapsed;

         var failures = new List<RuleResult>();
         var required = 0;
         var passedRequired = 0;
         foreach (var result in results)
         {
            if (result.Severity == RuleSeverity.Error)
            {
               required++;
               if (result.IsValid)
                  passedRequired++;
            }

            if (result.Error != null)
               ErrorCount++;
            else if (result.IsValid)
               PassedCount++;
            else
               failures.Add(result);
         }
         Failures = failures.AsReadOnly();
         FailedCount = failures.Count;

         if (MatchedCount == 0)
            Status = ValidationStatus.NoMatchingRules;
         else if (HasErrors)
            Status = ValidationStatus.Error;
         else
         {
            var passed = required == 0 || (mode == ValidationMode.Any ? passedRequired > 0 : passedRequired == required);
            Status = passed ? ValidationStatus.Passed : ValidationStatus.Failed;
         }
      }
   }
}
