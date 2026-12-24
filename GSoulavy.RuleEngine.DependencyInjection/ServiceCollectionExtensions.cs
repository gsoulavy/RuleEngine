using System;
using GSoulavy.RuleEngine;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection
{
   public sealed class RuleEngineOptions
   {
      public int ExpressionCacheCapacity { get; set; } = 256;
      public bool CaseSensitiveRuleKeys { get; set; }
      /// <summary>Invoked once per service provider when the shared kernel is first resolved.</summary>
      public Action<Kernel>? Initialize { get; set; }
   }

   public static class RuleEngineServiceCollectionExtensions
   {
      /// <summary>Register a singleton kernel and aliases for all four engine contracts.</summary>
      public static IServiceCollection AddRuleEngine(this IServiceCollection services,
         Action<RuleEngineOptions>? configure = null)
      {
         if (services == null)
            throw new ArgumentNullException(nameof(services));

         var options = new RuleEngineOptions();
         configure?.Invoke(options);
         var capacity = options.ExpressionCacheCapacity;
         if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(options.ExpressionCacheCapacity));
         var caseSensitive = options.CaseSensitiveRuleKeys;
         var initialize = options.Initialize;

         services.TryAddSingleton(_ =>
         {
            var kernel = new Kernel(caseSensitive, capacity);
            initialize?.Invoke(kernel);
            return kernel;
         });
         services.TryAddSingleton<IKernel>(provider => provider.GetRequiredService<Kernel>());
         services.TryAddSingleton<IRuleEngine>(provider => provider.GetRequiredService<Kernel>());
         services.TryAddSingleton<IParameterizedRuleEngine>(provider => provider.GetRequiredService<Kernel>());
         services.TryAddSingleton<IRuleGroupEngine>(provider => provider.GetRequiredService<Kernel>());
         return services;
      }

      /// <summary>Register one immutable set per fact type. Configure the shared kernel first if needed.</summary>
      public static IServiceCollection AddRuleSet<T>(this IServiceCollection services,
         Func<RuleSetBuilder<T>, RuleSet<T>> build)
      {
         if (build == null)
            throw new ArgumentNullException(nameof(build));
         services.AddRuleEngine();
         services.TryAddSingleton(provider =>
            build(RuleSet.For<T>(provider.GetRequiredService<IRuleGroupEngine>()))
            ?? throw new InvalidOperationException("The rule set factory must return a rule set."));
         return services;
      }
   }
}
