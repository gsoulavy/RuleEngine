using System;
using System.Collections.Generic;

namespace GSoulavy.RuleEngine
{
   public partial class Kernel
   {
      private enum Vote { Skipped, Advisory, Pass, Fail, Error }

      /// <summary>Evaluate in declaration order, stopping as soon as the decision is known.</summary>
      public bool ValidateGroup<T>(T fact, RuleGroup group, object? parameters = null)
      {
         var vote = Visit(group ?? throw new ArgumentNullException(nameof(group)), fact,
            new RuleParameters(parameters), false, null);
         return vote == Vote.Pass || vote == Vote.Advisory;
      }

      public RuleGroupResult ValidateGroupDetailed<T>(T fact, RuleGroup group, object? parameters = null)
         => InspectGroup(group, fact, parameters, false);

      public RuleGroupResult CheckGroup<T>(RuleGroup group, object? parameters = null)
         => InspectGroup<T>(group, default!, parameters, true);

      private RuleGroupResult InspectGroup<T>(RuleGroup group, T fact, object? parameters, bool check)
      {
         var report = new List<RuleGroupResult>(1);
         Visit(group ?? throw new ArgumentNullException(nameof(group)), fact, new RuleParameters(parameters), check, report);
         return report[0];
      }

      // A null results list selects the short-circuit path. Advisory-only subtrees have no vote,
      // including when nested inside a negation or a threshold.
      private Vote Visit<T>(RuleNode node, T fact, RuleParameters parameters, bool check, List<RuleGroupResult>? results)
      {
         if (node is RuleCondition condition)
         {
            var rule = condition.Rule;
            RuleResult? result = null;
            var vote = Vote.Skipped;
            if (check || rule.IsEnabled)
            {
               bool passed;
               if (results == null)
                  passed = condition.GetPredicate<T>() is Func<T, bool> predicate
                     ? predicate(fact)
                     : _expressions.GetOrCompile<T, bool>(rule.Expression, parameters, out _).Invoke(fact);
               else
               {
                  result = InspectRule(fact, rule.Expression, rule, check, parameters, condition);
                  passed = result.IsValid;
               }

               vote = result?.Error != null ? Vote.Error :
                  !check && rule.Severity != RuleSeverity.Error ? Vote.Advisory :
                  passed ? Vote.Pass : Vote.Fail;
            }

            results?.Add(new RuleGroupResult(node, result?.Status ?? ValidationStatus.NoMatchingRules,
               check, result, Array.Empty<RuleGroupResult>()));
            return vote;
         }

         var group = (RuleGroup)node;
         var children = results == null ? null : new List<RuleGroupResult>(group.Children.Count);
         var passes = 0;
         var failures = 0;
         var advisory = false;
         var error = false;
         var remaining = group.Children.Count;
         foreach (var child in group.Children)
         {
            remaining--;
            var vote = Visit(child, fact, parameters, check, children);
            switch (vote)
            {
               case Vote.Pass: passes++; break;
               case Vote.Fail: failures++; break;
               case Vote.Advisory: advisory = true; break;
               case Vote.Error: error = true; break;
            }
            if (results == null)
            {
               if (group.Operator == RuleOperator.All && failures > 0)
                  return Vote.Fail;
               if (group.Operator == RuleOperator.Any && passes > 0)
                  return Vote.Pass;
               if (group.Operator == RuleOperator.AtLeast && passes + failures > 0)
               {
                  if (passes >= group.Minimum)
                     return Vote.Pass;
                  if (passes + remaining < group.Minimum)
                     return Vote.Fail;
               }
            }
         }

         var decision = Decide(group, passes, failures, advisory, error, check);
         results?.Add(new RuleGroupResult(node, decision switch
         {
            Vote.Error => ValidationStatus.Error,
            Vote.Skipped => ValidationStatus.NoMatchingRules,
            Vote.Fail => ValidationStatus.Failed,
            _ => ValidationStatus.Passed
         }, check, null, children!.AsReadOnly()));
         return decision;
      }

      private static Vote Decide(RuleGroup group, int passes, int failures, bool advisory, bool error, bool check)
      {
         if (error)
            return Vote.Error;
         if (check)
            return Vote.Pass;
         if (passes + failures == 0)
            return advisory ? Vote.Advisory : Vote.Skipped;

         var passed = group.Operator switch
         {
            RuleOperator.All => failures == 0,
            RuleOperator.Any => passes > 0,
            RuleOperator.Not => failures == 1,
            RuleOperator.AtLeast => passes >= group.Minimum,
            _ => throw new InvalidOperationException()
         };
         return passed ? Vote.Pass : Vote.Fail;
      }
   }
}
