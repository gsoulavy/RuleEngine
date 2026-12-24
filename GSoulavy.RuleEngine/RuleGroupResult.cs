using System.Collections.Generic;
using System.Linq;

namespace GSoulavy.RuleEngine
{
   /// <summary>A diagnostic tree mirroring the definition, including skipped leaves.</summary>
   public sealed class RuleGroupResult
   {
      public RuleNode Node { get; }
      public ValidationStatus Status { get; }
      public bool IsValid => Status == ValidationStatus.Passed;
      public bool IsCheck { get; }
      public RuleResult? Result { get; }
      public IReadOnlyList<RuleGroupResult> Children { get; }
      public IEnumerable<RuleResult> Results => Result == null
         ? Children.SelectMany(child => child.Results)
         : new[] {Result};

      internal RuleGroupResult(RuleNode node, ValidationStatus status, bool check, RuleResult? result,
         IReadOnlyList<RuleGroupResult> children)
      {
         Node = node;
         Status = status;
         IsCheck = check;
         Result = result;
         Children = children;
      }
   }

   public interface IRuleGroupEngine : IParameterizedRuleEngine
   {
      bool ValidateGroup<T>(T fact, RuleGroup group, object? parameters = null);
      RuleGroupResult ValidateGroupDetailed<T>(T fact, RuleGroup group, object? parameters = null);
      RuleGroupResult CheckGroup<T>(RuleGroup group, object? parameters = null);
   }
}
