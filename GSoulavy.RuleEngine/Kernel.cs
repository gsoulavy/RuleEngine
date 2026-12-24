using System;

namespace GSoulavy.RuleEngine
{
   public partial class Kernel : IRuleEngine
   {
      private const int DefaultExpressionCacheCapacity = 256;
      private readonly CompiledExpressionCache _expressions;
      private readonly StringComparer _keyComparer;

      /// <summary>Creates a kernel with case-insensitive rule keys and a 256-entry cache.</summary>
      public Kernel() : this(caseSensitiveRuleKeys: false)
      {
      }

      /// <summary>Creates a kernel with case-insensitive rule keys and the specified cache capacity.</summary>
      public Kernel(int expressionCacheCapacity) : this(false, expressionCacheCapacity)
      {
      }

      /// <param name="caseSensitiveRuleKeys">Use ordinal, case-sensitive key matching as in version 1.</param>
      /// <param name="expressionCacheCapacity">Maximum number of cached delegates. Must be positive.</param>
      public Kernel(bool caseSensitiveRuleKeys, int expressionCacheCapacity = DefaultExpressionCacheCapacity)
      {
         if (expressionCacheCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(expressionCacheCapacity));

         _keyComparer = caseSensitiveRuleKeys ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
         _expressions = new CompiledExpressionCache(expressionCacheCapacity);
      }

      public bool Validate<T>(T fact, string rule)
      {
         return Evaluate<T, bool>(fact, rule);
      }

      public bool ValidateAll<T>(T fact, string? key = null)
      {
         var matched = false;
         foreach (var rule in _rules)
         {
            if (!rule.IsEnabled || !MatchesKey(rule, key))
               continue;

            matched = true;
            if (!Validate(fact, rule.Expression))
               return false;
         }

         return matched;
      }

      public bool ValidateAny<T>(T fact, string? key = null)
      {
         foreach (var rule in _rules)
         {
            if (rule.IsEnabled && MatchesKey(rule, key) && Validate(fact, rule.Expression))
               return true;
         }

         return false;
      }

      public TR Evaluate<T, TR>(T fact, string rule)
      {
         var evaluate = Compile<T, TR>(rule);
         return evaluate(fact);
      }

      /// <summary>Gets a reusable delegate for the expression, fact type and result type.</summary>
      public Func<T, TR> Compile<T, TR>(string rule)
      {
         CheckExpression(rule);
         return _expressions.GetOrCompile<T, TR>(rule, out _);
      }

      public CacheStatistics GetCacheStatistics() => _expressions.GetStatistics();

      private static void CheckExpression(string rule)
      {
         if (rule == null)
            throw new ArgumentNullException(nameof(rule));
         if (string.IsNullOrWhiteSpace(rule))
            throw new ArgumentException("An expression is required.", nameof(rule));
      }
   }
}
