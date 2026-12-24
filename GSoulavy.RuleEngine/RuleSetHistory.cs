using System;
using System.Collections.Generic;

namespace GSoulavy.RuleEngine
{
   /// <summary>In-memory revision history for one named rule set. Only checked versions can become active.</summary>
   public sealed class RuleSetHistory<T>
   {
      private readonly object _gate = new object();
      private readonly Dictionary<string, RuleSetVersion<T>> _byVersion =
         new Dictionary<string, RuleSetVersion<T>>(StringComparer.Ordinal);
      private readonly List<RuleSetVersion<T>> _versions = new List<RuleSetVersion<T>>();
      private volatile RuleSetVersion<T>? _active;

      public string Name { get; }
      public RuleSetVersion<T>? Active => _active;

      public RuleSetHistory(string name)
      {
         if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A rule set name is required.", nameof(name));
         Name = name;
      }

      public IReadOnlyList<RuleSetVersion<T>> GetVersions()
      {
         lock (_gate)
            return _versions.ToArray();
      }

      public RuleSetVersion<T> GetVersion(string version)
      {
         lock (_gate)
            return _byVersion[version];
      }

      /// <summary>Check, record and activate a new revision. Existing labels cannot be overwritten.</summary>
      public bool TryPublish(RuleSetVersion<T> candidate, out RuleGroupResult check, object? parameters = null)
      {
         if (candidate == null)
            throw new ArgumentNullException(nameof(candidate));
         if (!StringComparer.Ordinal.Equals(Name, candidate.Name))
            throw new ArgumentException("The candidate belongs to a different rule set.", nameof(candidate));

         // Compile outside the lock. The definition checked is the same snapshot stored below.
         check = candidate.Rules.Check(parameters);
         if (!check.IsValid)
            return false;
         lock (_gate)
         {
            if (_byVersion.ContainsKey(candidate.Version))
               throw new InvalidOperationException($"Version '{candidate.Version}' already exists.");
            _byVersion.Add(candidate.Version, candidate);
            _versions.Add(candidate);
            _active = candidate;
            return true;
         }
      }

      /// <summary>Recheck a recorded revision with the current parameter types before switching to it.</summary>
      public bool TryActivate(string version, out RuleGroupResult check, object? parameters = null)
      {
         var candidate = GetVersion(version);
         check = candidate.Rules.Check(parameters);
         if (!check.IsValid)
            return false;
         lock (_gate)
            _active = candidate;
         return true;
      }
   }
}
