namespace GSoulavy.RuleEngine
{
   /// <summary>Optional business metadata for an IRule. Codes are supplied by the application.</summary>
   public interface IRuleMetadata
   {
      string? Code { get; }
      string? Name { get; }
      string? FailureMessage { get; }
      RuleSeverity Severity { get; }
   }

   /// <summary>Only Error rules participate in the decision. Technical errors always take precedence.</summary>
   public enum RuleSeverity
   {
      Error,
      Warning,
      Information
   }
}
