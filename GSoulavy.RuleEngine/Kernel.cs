using System;

namespace GSoulavy.RuleEngine
{
   public partial class Kernel : IParameterizedRuleEngine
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

      public bool Validate<T>(T fact, string rule) => Validate(fact, rule, null);

      public bool Validate<T>(T fact, string rule, object? parameters) => Evaluate<T, bool>(fact, rule, parameters);

      public bool ValidateAll<T>(T fact, string? key = null) => ValidateAll(fact, key, null);

      public bool ValidateAll<T>(T fact, string? key, object? parameters)
         => ValidateGroup(fact, key, new RuleParameters(parameters), requireAll: true);

      public bool ValidateAny<T>(T fact, string? key = null) => ValidateAny(fact, key, null);

      public bool ValidateAny<T>(T fact, string? key, object? parameters)
         => ValidateGroup(fact, key, new RuleParameters(parameters), requireAll: false);

      private bool ValidateGroup<T>(T fact, string? key, RuleParameters parameters, bool requireAll)
      {
         var matched = false;
         var hasRequired = false;
         foreach (var rule in _rules)
         {
            if (!rule.IsEnabled || !MatchesKey(rule, key))
               continue;

            matched = true;
            var passed = _expressions.GetOrCompile<T, bool>(rule.Expression, parameters, out _).Invoke(fact);
            if (rule.Severity != RuleSeverity.Error)
               continue;

            hasRequired = true;
            if (requireAll ? !passed : passed)
               return passed;
         }

         return matched && (requireAll || !hasRequired);
      }

      public TR Evaluate<T, TR>(T fact, string rule) => Evaluate<T, TR>(fact, rule, null);

      public TR Evaluate<T, TR>(T fact, string rule, object? parameters)
         => GetExpression<T, TR>(rule, parameters).Invoke(fact);

      /// <summary>Gets a reusable delegate for the expression, fact type and result type.</summary>
      public Func<T, TR> Compile<T, TR>(string rule) => Compile<T, TR>(rule, null);

      /// <summary>Bind this call's parameter values to a cached expression.</summary>
      public Func<T, TR> Compile<T, TR>(string rule, object? parameters)
         => GetExpression<T, TR>(rule, parameters).AsDelegate();

      private CompiledExpressionCache.BoundExpression<T, TR> GetExpression<T, TR>(string rule, object? parameters)
      {
         CheckExpression(rule);
         return _expressions.GetOrCompile<T, TR>(rule, new RuleParameters(parameters), out _);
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
