using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace GSoulavy.RuleEngine
{
   public partial class Kernel
   {
      /// <summary>Evaluates a single expression and reports compilation or execution errors.</summary>
      public ValidationResult ValidateDetailed<T>(T fact, string rule)
         => ValidateDetailed(fact, rule, null);

      public ValidationResult ValidateDetailed<T>(T fact, string rule, object? parameters)
      {
         CheckExpression(rule);
         var result = InspectRule(fact, rule, null, false, new RuleParameters(parameters));
         return new ValidationResult(ValidationMode.Single, null, new List<RuleResult> {result}, result.Elapsed);
      }

      /// <summary>Evaluates every matching enabled rule and requires all Error-severity rules to pass.</summary>
      public ValidationResult ValidateAllDetailed<T>(T fact, string? key = null)
         => ValidateAllDetailed(fact, key, null);

      public ValidationResult ValidateAllDetailed<T>(T fact, string? key, object? parameters)
         => InspectRules(_rules, fact, key, ValidationMode.All, new RuleParameters(parameters));

      /// <summary>Evaluates every matching enabled rule. Any error makes the report unsuccessful.</summary>
      public ValidationResult ValidateAnyDetailed<T>(T fact, string? key = null)
         => ValidateAnyDetailed(fact, key, null);

      public ValidationResult ValidateAnyDetailed<T>(T fact, string? key, object? parameters)
         => InspectRules(_rules, fact, key, ValidationMode.Any, new RuleParameters(parameters));

      /// <summary>Checks Boolean compilation for all matching rules, including disabled ones, without invoking them.</summary>
      public ValidationResult CheckRules<T>(string? key = null)
         => CheckRules<T>(key, null);

      public ValidationResult CheckRules<T>(string? key, object? parameters)
         => InspectRules<T>(_rules, default!, key, ValidationMode.Check, new RuleParameters(parameters));

      private ValidationResult InspectRules<T>(RuleInfo[] rules, T fact, string? key, ValidationMode mode,
         RuleParameters parameters)
      {
         var timer = Stopwatch.StartNew();
         var results = new List<RuleResult>();
         var checkOnly = mode == ValidationMode.Check;
         foreach (var rule in rules)
         {
            if ((checkOnly || rule.IsEnabled) && MatchesKey(rule, key))
               results.Add(InspectRule(fact, rule.Expression, rule, checkOnly, parameters));
         }

         return new ValidationResult(mode, key, results, timer.Elapsed);
      }

      private RuleResult InspectRule<T>(T fact, string expression, RuleInfo? rule, bool checkOnly,
         RuleParameters parameters, RuleCondition? condition = null)
      {
         var timer = Stopwatch.StartNew();
         var stage = RuleErrorStage.Compilation;
         var cacheHit = false;
         var passed = false;
         RuleError? error = null;
         try
         {
            var typed = condition?.GetPredicate<T>();
            if (typed != null)
            {
               stage = RuleErrorStage.Evaluation;
               passed = checkOnly || typed(fact);
            }
            else
            {
               var predicate = _expressions.GetOrCompile<T, bool>(expression, parameters, out cacheHit);
               stage = RuleErrorStage.Evaluation;
               passed = checkOnly || predicate.Invoke(fact);
            }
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
