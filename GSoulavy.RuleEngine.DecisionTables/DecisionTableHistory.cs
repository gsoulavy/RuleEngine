using System;
using System.Collections.Generic;

namespace GSoulavy.RuleEngine.DecisionTables
{
   /// <summary>Checked publication and rollback for one named table. Capture Active once per operation.</summary>
   public sealed class DecisionTableHistory<TInput, TOutput>
   {
      private readonly object _gate = new object();
      private readonly Dictionary<string, DecisionTable<TInput, TOutput>> _versions =
         new Dictionary<string, DecisionTable<TInput, TOutput>>(StringComparer.Ordinal);
      private readonly List<DecisionTable<TInput, TOutput>> _history = new List<DecisionTable<TInput, TOutput>>();
      private volatile DecisionTable<TInput, TOutput>? _active;

      public string Name { get; }
      public DecisionTable<TInput, TOutput>? Active => _active;

      public DecisionTableHistory(string name)
      {
         if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Expected a table name.", nameof(name));
         Name = name;
      }

      public IReadOnlyList<DecisionTable<TInput, TOutput>> GetVersions()
      {
         lock (_gate)
            return _history.ToArray();
      }

      public DecisionTable<TInput, TOutput> GetVersion(string version)
      {
         lock (_gate)
            return _versions[version];
      }

      public bool TryPublish(DecisionTable<TInput, TOutput> candidate, out DecisionAnalysis analysis,
         object? parameters = null)
      {
         if (candidate == null)
            throw new ArgumentNullException(nameof(candidate));
         if (candidate.Name != Name || candidate.Version == null)
            throw new ArgumentException("Supply a versioned table with the same name.", nameof(candidate));

         analysis = candidate.Analyze(parameters);
         if (!analysis.IsValid)
            return false;
         lock (_gate)
         {
            if (_versions.ContainsKey(candidate.Version))
               throw new InvalidOperationException($"Version '{candidate.Version}' already exists.");
            _versions.Add(candidate.Version, candidate);
            _history.Add(candidate);
            _active = candidate;
            return true;
         }
      }

      public bool TryActivate(string version, out DecisionAnalysis analysis, object? parameters = null)
      {
         var table = GetVersion(version);
         analysis = table.Analyze(parameters);
         if (!analysis.IsValid)
            return false;
         lock (_gate)
            _active = table;
         return true;
      }
   }
}
