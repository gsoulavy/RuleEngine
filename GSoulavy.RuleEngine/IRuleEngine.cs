using System;
using System.Collections.Generic;

namespace GSoulavy.RuleEngine
{
   /// <summary>Extends the original validation contract without changing existing IKernel implementations.</summary>
   public interface IRuleEngine : IKernel
   {
      TR Evaluate<T, TR>(T fact, string rule);
      Func<T, TR> Compile<T, TR>(string rule);

      ValidationResult ValidateDetailed<T>(T fact, string rule);
      ValidationResult ValidateAllDetailed<T>(T fact, string? key = null);
      ValidationResult ValidateAnyDetailed<T>(T fact, string? key = null);
      ValidationResult CheckRules<T>(string? key = null);
      CacheStatistics GetCacheStatistics();

      int RuleCount { get; }
      IReadOnlyList<RuleInfo> GetRules(string? key = null);
      Guid RegisterRule(IRule rule);
      bool UpdateRule(Guid id, IRule replacement);
      bool SetRuleEnabled(Guid id, bool enabled);
      bool RemoveRule(Guid id);
      int RemoveRulesByKey(string key);
      void ReplaceRules(IEnumerable<IRule> rules);
      int ClearRules();
   }
}
