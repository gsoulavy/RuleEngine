using System;
using System.Collections.Generic;
using System.Threading;

namespace GSoulavy.RuleEngine
{
   /// <summary>A named revision of an immutable definition. Labels are opaque, ordinal strings.</summary>
   public sealed class RuleSetVersion<T>
   {
      public string Name { get; }
      public string Version { get; }
      public RuleSet<T> Rules { get; }

      public RuleSetVersion(string name, string version, RuleSet<T> rules)
      {
         if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A rule set name is required.", nameof(name));
         if (string.IsNullOrWhiteSpace(version))
            throw new ArgumentException("A version label is required.", nameof(version));
         Name = name;
         Version = version;
         Rules = rules ?? throw new ArgumentNullException(nameof(rules));
      }

      /// <summary>Copy the registrations without adding or replacing any live rules.</summary>
      public static RuleSetVersion<T> FromEngine(IRuleGroupEngine engine, string name, string version, string? key = null)
         => new RuleSetVersion<T>(name, version, new RuleSet<T>(RuleGroup.FromEngine(engine, key), engine));

      public RuleSimulationResult Simulate(IEnumerable<T> facts, object? parameters = null,
         CancellationToken cancellationToken = default)
      {
         if (facts == null)
            throw new ArgumentNullException(nameof(facts));
         cancellationToken.ThrowIfCancellationRequested();

         var results = new List<RuleGroupResult>();
         foreach (var fact in facts)
         {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(Rules.ValidateDetailed(fact, parameters));
         }
         return new RuleSimulationResult(Name, Version, results);
      }

      /// <summary>Evaluate the same fact on both versions before advancing the input sequence.</summary>
      public RuleImpactReport Compare(RuleSetVersion<T> proposed, IEnumerable<T> facts,
         object? parameters = null, object? proposedParameters = null, CancellationToken cancellationToken = default)
      {
         if (proposed == null)
            throw new ArgumentNullException(nameof(proposed));
         if (!StringComparer.Ordinal.Equals(Name, proposed.Name))
            throw new ArgumentException("The proposed version belongs to a different rule set.", nameof(proposed));
         if (facts == null)
            throw new ArgumentNullException(nameof(facts));
         cancellationToken.ThrowIfCancellationRequested();

         var before = new List<RuleGroupResult>();
         var after = new List<RuleGroupResult>();
         foreach (var fact in facts)
         {
            cancellationToken.ThrowIfCancellationRequested();
            before.Add(Rules.ValidateDetailed(fact, parameters));
            cancellationToken.ThrowIfCancellationRequested();
            after.Add(proposed.Rules.ValidateDetailed(fact, proposedParameters ?? parameters));
         }
         return new RuleImpactReport(new RuleSimulationResult(Name, Version, before),
            new RuleSimulationResult(Name, proposed.Version, after));
      }
   }
}
