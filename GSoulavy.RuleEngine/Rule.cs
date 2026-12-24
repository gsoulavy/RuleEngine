namespace GSoulavy.RuleEngine
{
   public class Rule : IRule, IRuleMetadata
   {
      public string? Key { get; set; }
      public string Expression { get; set; } = string.Empty;
      public string? Code { get; set; }
      public string? Name { get; set; }
      public string? FailureMessage { get; set; }
      public RuleSeverity Severity { get; set; } = RuleSeverity.Error;
   }
}
