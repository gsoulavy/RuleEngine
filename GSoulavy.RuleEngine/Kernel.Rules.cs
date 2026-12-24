using System;
using System.Collections.Generic;
using System.Linq;

namespace GSoulavy.RuleEngine
{
   public partial class Kernel
   {
      // Writers publish a new array for each change. Readers keep their snapshot
      // for the whole validation, including while a rule calls back into user code.
      private readonly object _writeLock = new object();
      private volatile RuleInfo[] _rules = Array.Empty<RuleInfo>();

      public int RuleCount => _rules.Length;

      private bool MatchesKey(RuleInfo rule, string? key)
      {
         return key == null || _keyComparer.Equals(rule.Key, key);
      }

      /// <summary>Returns a read-only snapshot in registration order, including disabled rules.</summary>
      public IReadOnlyList<RuleInfo> GetRules(string? key = null)
      {
         return Array.AsReadOnly(_rules.Where(rule => MatchesKey(rule, key)).ToArray());
      }

      public void AddRule(IRule rule) => RegisterRule(rule);

      /// <summary>Registers an enabled rule and returns its ID for subsequent changes.</summary>
      public Guid RegisterRule(IRule rule)
      {
         var registration = new RuleInfo(rule, nameof(rule));
         AddRegistrations(new[] {registration});
         return registration.Id;
      }

      public void AddRules(IEnumerable<IRule> rules) => AddRegistrations(CreateRegistrations(rules));

      /// <summary>Replaces the entire rule set in one write. All replacements receive new IDs.</summary>
      public void ReplaceRules(IEnumerable<IRule> rules)
      {
         Publish(CreateRegistrations(rules));
      }

      /// <summary>Compile a proposed batch without invoking predicates or changing the active set.</summary>
      public ValidationResult CheckProposedRules<T>(IEnumerable<IRule> rules, object? parameters = null)
         => CheckCandidates<T>(CreateRegistrations(rules), parameters);

      /// <summary>Publish the exact snapshot checked, only for a nonempty, successfully compiled batch.</summary>
      public bool TryReplaceRules<T>(IEnumerable<IRule> rules, out ValidationResult report, object? parameters = null)
      {
         var candidates = CreateRegistrations(rules);
         report = CheckCandidates<T>(candidates, parameters);
         if (!report.IsValid)
            return false;

         Publish(candidates);
         return true;
      }

      private ValidationResult CheckCandidates<T>(RuleInfo[] rules, object? parameters)
         => InspectRules<T>(rules, default!, null, ValidationMode.Check, new RuleParameters(parameters));

      private void Publish(RuleInfo[] replacements)
      {
         lock (_writeLock)
            _rules = replacements;
      }

      private static RuleInfo[] CreateRegistrations(IEnumerable<IRule> rules)
      {
         return CheckBatch(rules).Select(rule => new RuleInfo(rule, nameof(rules))).ToArray();
      }

      private void AddRegistrations(RuleInfo[] additions)
      {
         if (additions.Length == 0)
            return;

         lock (_writeLock)
         {
            var current = _rules;
            var updated = new RuleInfo[current.Length + additions.Length];
            current.CopyTo(updated, 0);
            additions.CopyTo(updated, current.Length);
            _rules = updated;
         }
      }

      /// <summary>Replaces one rule in place, retaining its ID, order and enabled state.</summary>
      public bool UpdateRule(Guid id, IRule replacement)
      {
         var updated = new RuleInfo(replacement, nameof(replacement), id);
         return ChangeRule(id, current => updated.WithEnabled(current.IsEnabled));
      }

      public bool SetRuleEnabled(Guid id, bool enabled)
      {
         return ChangeRule(id, current => current.WithEnabled(enabled));
      }

      private bool ChangeRule(Guid id, Func<RuleInfo, RuleInfo> change)
      {
         lock (_writeLock)
         {
            var current = _rules;
            var index = Array.FindIndex(current, rule => rule.Id == id);
            if (index < 0)
               return false;

            var replacement = change(current[index]);
            if (!ReferenceEquals(replacement, current[index]))
            {
               var updated = (RuleInfo[])current.Clone();
               updated[index] = replacement;
               _rules = updated;
            }

            return true;
         }
      }

      public bool RemoveRule(Guid id) => RemoveMatching(rule => rule.Id == id) != 0;

      public int RemoveRulesByKey(string key)
      {
         if (key == null)
            throw new ArgumentNullException(nameof(key));

         return RemoveMatching(rule => _keyComparer.Equals(rule.Key, key));
      }

      private int RemoveMatching(Predicate<RuleInfo> match)
      {
         lock (_writeLock)
         {
            var current = _rules;
            var remaining = Array.FindAll(current, rule => !match(rule));
            var removed = current.Length - remaining.Length;
            if (removed > 0)
               _rules = remaining;

            return removed;
         }
      }

      public int ClearRules()
      {
         lock (_writeLock)
         {
            var count = _rules.Length;
            _rules = Array.Empty<RuleInfo>();
            return count;
         }
      }

      public void RemoveRule(IRule rule)
      {
         if (rule == null)
            throw new ArgumentNullException(nameof(rule));

         RemoveRegistrations(new[] {rule});
      }

      public void RemoveRules(IEnumerable<IRule> rules)
      {
         RemoveRegistrations(CheckBatch(rules));
      }

      private void RemoveRegistrations(IEnumerable<IRule> rules)
      {
         // Enumerate caller data and read potentially user-defined properties before locking.
         var removals = rules.Select(rule => (Source: rule, rule.Key, rule.Expression)).ToArray();
         if (removals.Length == 0)
            return;

         lock (_writeLock)
         {
            var updated = new List<RuleInfo>(_rules);
            foreach (var removal in removals)
            {
               // An edited source may now have the same values as a different registration.
               var index = updated.FindIndex(r => r.IsSource(removal.Source));
               if (index < 0)
                  index = updated.FindIndex(r => _keyComparer.Equals(r.Key, removal.Key) &&
                                                 r.Expression == removal.Expression);

               if (index >= 0)
                  updated.RemoveAt(index);
            }

            if (updated.Count != _rules.Length)
               _rules = updated.ToArray();
         }
      }

      private static IEnumerable<IRule> CheckBatch(IEnumerable<IRule> rules)
      {
         if (rules == null)
            throw new ArgumentNullException(nameof(rules));

         foreach (var rule in rules)
         {
            if (rule == null)
               throw new ArgumentException("A rule collection cannot contain null entries.", nameof(rules));

            yield return rule;
         }
      }
   }
}
