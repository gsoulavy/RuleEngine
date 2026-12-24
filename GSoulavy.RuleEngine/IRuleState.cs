namespace GSoulavy.RuleEngine
{
   /// <summary>Optional initial state for new registrations. Other rules start enabled.</summary>
   public interface IRuleState
   {
      bool IsEnabled { get; }
   }
}
