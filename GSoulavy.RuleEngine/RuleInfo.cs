using System;

namespace GSoulavy.RuleEngine
{
   /// <summary>An immutable registration. Duplicate rules have distinct IDs.</summary>
   public sealed class RuleInfo : IRuleMetadata
   {
      // Preserve removal by source identity without retaining the caller's object graph.
      private readonly WeakReference<IRule> _source;

      public Guid Id { get; }
      public string? Key { get; }
      public string Expression { get; }
      public bool IsEnabled { get; }
      public string? Code { get; }
      public string? Name { get; }
      public string? FailureMessage { get; }
      public RuleSeverity Severity { get; }

      internal RuleInfo(IRule rule, string parameterName, Guid? id = null)
      {
         if (rule == null)
            throw new ArgumentNullException(parameterName);

         Key = rule.Key;
         Expression = rule.Expression;
         if (string.IsNullOrWhiteSpace(Expression))
            throw new ArgumentException("A rule must have an expression.", parameterName);

         if (rule is IRuleMetadata metadata)
         {
            Code = metadata.Code;
            Name = metadata.Name;
            FailureMessage = metadata.FailureMessage;
            Severity = metadata.Severity;
            if (Severity != RuleSeverity.Error && Severity != RuleSeverity.Warning && Severity != RuleSeverity.Information)
               throw new ArgumentException("Unknown rule severity.", parameterName);
         }

         Id = id ?? Guid.NewGuid();
         IsEnabled = (rule as IRuleState)?.IsEnabled ?? true;
         _source = new WeakReference<IRule>(rule);
      }

      private RuleInfo(RuleInfo rule, bool enabled)
      {
         Id = rule.Id;
         Key = rule.Key;
         Expression = rule.Expression;
         Code = rule.Code;
         Name = rule.Name;
         FailureMessage = rule.FailureMessage;
         Severity = rule.Severity;
         IsEnabled = enabled;
         _source = rule._source;
      }

      internal RuleInfo WithEnabled(bool enabled)
      {
         return IsEnabled == enabled ? this : new RuleInfo(this, enabled);
      }

      internal bool IsSource(IRule rule)
      {
         return _source.TryGetTarget(out var source) && ReferenceEquals(source, rule);
      }
   }
}
