namespace GSoulavy.RuleEngine
{
   public class Rule : IRule
   {
      public string? Key { get; set; }
      public string Expression { get; set; } = string.Empty;
   }
}
