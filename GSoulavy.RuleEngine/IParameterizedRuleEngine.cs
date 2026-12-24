using System;
using System.Collections.Generic;

namespace GSoulavy.RuleEngine
{
   /// <summary>Named parameter binding and checked rule-set replacement, added in 3.0.</summary>
   public interface IParameterizedRuleEngine : IRuleEngine
   {
      bool Validate<T>(T fact, string rule, object? parameters);
      bool ValidateAll<T>(T fact, string? key, object? parameters);
      bool ValidateAny<T>(T fact, string? key, object? parameters);
      TR Evaluate<T, TR>(T fact, string rule, object? parameters);
      Func<T, TR> Compile<T, TR>(string rule, object? parameters);
      ValidationResult ValidateDetailed<T>(T fact, string rule, object? parameters);
      ValidationResult ValidateAllDetailed<T>(T fact, string? key, object? parameters);
      ValidationResult ValidateAnyDetailed<T>(T fact, string? key, object? parameters);
      ValidationResult CheckRules<T>(string? key, object? parameters);
      ValidationResult CheckProposedRules<T>(IEnumerable<IRule> rules, object? parameters = null);
      bool TryReplaceRules<T>(IEnumerable<IRule> rules, out ValidationResult report, object? parameters = null);
   }
}
