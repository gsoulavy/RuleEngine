namespace GSoulavy.RuleEngine
{
   public class Rule : IRule, IRuleMetadata
   {
      /// <summary>Create one expression leaf for a logical group.</summary>
      public static RuleCondition When(string expression) => new RuleCondition(new Rule {Expression = expression});

      /// <summary>Create a strongly typed predicate without parsing an expression string.</summary>
      public static RuleCondition When<T>(System.Func<T, bool> predicate)
         => new RuleCondition(new Rule {Expression = RuleCondition.PredicateLabel},
            predicate ?? throw new System.ArgumentNullException(nameof(predicate)));

      public string? Key { get; set; }
      public string Expression { get; set; } = string.Empty;
      public string? Code { get; set; }
      public string? Name { get; set; }
      public string? FailureMessage { get; set; }
      public RuleSeverity Severity { get; set; } = RuleSeverity.Error;
   }
}
