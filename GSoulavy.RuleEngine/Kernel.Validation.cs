using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace GSoulavy.RuleEngine
{
   public partial class Kernel
   {
      /// <summary>Evaluates a single expression and reports compilation or execution errors.</summary>
      public ValidationResult ValidateDetailed<T>(T fact, string rule)
      {
         CheckExpression(rule);
         var result = InspectRule(fact, rule, null, false);
         return new ValidationResult(ValidationMode.Single, null, new List<RuleResult> {result}, result.Elapsed);
      }

      /// <summary>Evaluates every matching enabled rule and requires all of them to pass.</summary>
      public ValidationResult ValidateAllDetailed<T>(T fact, string? key = null)
      {
         return InspectRules(fact, key, ValidationMode.All);
      }

      /// <summary>Evaluates every matching enabled rule. Any error makes the report unsuccessful.</summary>
      public ValidationResult ValidateAnyDetailed<T>(T fact, string? key = null)
      {
         return InspectRules(fact, key, ValidationMode.Any);
      }

      /// <summary>Checks Boolean compilation for all matching rules, including disabled ones, without invoking them.</summary>
      public ValidationResult CheckRules<T>(string? key = null)
      {
         return InspectRules<T>(default!, key, ValidationMode.Check);
      }

      private ValidationResult InspectRules<T>(T fact, string? key, ValidationMode mode)
      {
         var timer = Stopwatch.StartNew();
         var results = new List<RuleResult>();
         var checkOnly = mode == ValidationMode.Check;
         foreach (var rule in _rules)
         {
            if ((checkOnly || rule.IsEnabled) && MatchesKey(rule, key))
               results.Add(InspectRule(fact, rule.Expression, rule, checkOnly));
         }

         return new ValidationResult(mode, key, results, timer.Elapsed);
      }

      private RuleResult InspectRule<T>(T fact, string expression, RuleInfo? rule, bool checkOnly)
      {
         var timer = Stopwatch.StartNew();
         var stage = RuleErrorStage.Compilation;
         var cacheHit = false;
         var passed = false;
         RuleError? error = null;
         try
         {
            var predicate = _expressions.GetOrCompile<T, bool>(expression, out cacheHit);
            stage = RuleErrorStage.Evaluation;
            passed = checkOnly || predicate(fact);
         }
         catch (Exception ex) when (IsReportable(ex))
         {
            error = new RuleError(stage, ex);
         }

         return new RuleResult(rule, expression, passed, error, timer.Elapsed, cacheHit);
      }

      private static bool IsReportable(Exception exception)
      {
         return !(exception is OperationCanceledException || exception is OutOfMemoryException ||
                  exception is StackOverflowException || exception is AccessViolationException);
      }
   }
}
