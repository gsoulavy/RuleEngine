using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;

namespace GSoulavy.RuleEngine.DecisionTables
{
   public sealed class DecisionSimulation<TOutput>
   {
      public IReadOnlyList<DecisionResult<TOutput>> Results { get; }
      public IReadOnlyDictionary<string, int> RowHits { get; }
      public int TotalCount => Results.Count;
      public int MatchedCount { get; }
      public int DefaultedCount { get; }
      public int NoMatchCount { get; }
      public int ConflictCount { get; }
      public int ErrorCount { get; }

      internal DecisionSimulation(IEnumerable<string> ids, List<DecisionResult<TOutput>> results)
      {
         Results = results.AsReadOnly();
         var hits = ids.ToDictionary(id => id, _ => 0, StringComparer.OrdinalIgnoreCase);
         foreach (var result in results)
         {
            foreach (var id in result.MatchedRows)
               hits[id]++;
            switch (result.Status)
            {
               case DecisionStatus.Matched: MatchedCount++; break;
               case DecisionStatus.Defaulted: DefaultedCount++; break;
               case DecisionStatus.NoMatch: NoMatchCount++; break;
               case DecisionStatus.Conflict: ConflictCount++; break;
               case DecisionStatus.Error: ErrorCount++; break;
            }
         }
         RowHits = new ReadOnlyDictionary<string, int>(hits);
      }
   }

   public sealed class DecisionImpact<TOutput>
   {
      public DecisionSimulation<TOutput> Current { get; }
      public DecisionSimulation<TOutput> Proposed { get; }
      public IReadOnlyList<int> ChangedIndices { get; }
      public int ChangedDecisionCount => ChangedIndices.Count;

      internal DecisionImpact(DecisionSimulation<TOutput> current, DecisionSimulation<TOutput> proposed,
         List<int> changed)
      {
         Current = current;
         Proposed = proposed;
         ChangedIndices = changed.AsReadOnly();
      }
   }

   public sealed partial class DecisionTable<TInput, TOutput>
   {
      public DecisionSimulation<TOutput> Simulate(IEnumerable<TInput> inputs, object? parameters = null,
         CancellationToken cancellationToken = default)
      {
         if (inputs == null)
            throw new ArgumentNullException(nameof(inputs));
         cancellationToken.ThrowIfCancellationRequested();
         var results = new List<DecisionResult<TOutput>>();
         foreach (var input in inputs)
         {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(Evaluate(input, parameters));
         }
         return new DecisionSimulation<TOutput>(Rows.Select(r => r.Id), results);
      }

      public DecisionImpact<TOutput> Compare(DecisionTable<TInput, TOutput> proposed, IEnumerable<TInput> inputs,
         object? parameters = null, object? proposedParameters = null, CancellationToken cancellationToken = default)
      {
         if (proposed == null)
            throw new ArgumentNullException(nameof(proposed));
         if (inputs == null)
            throw new ArgumentNullException(nameof(inputs));
         if (proposed.Name != Name)
            throw new ArgumentException("Expected the same table name.", nameof(proposed));

         cancellationToken.ThrowIfCancellationRequested();
         var before = new List<DecisionResult<TOutput>>();
         var after = new List<DecisionResult<TOutput>>();
         var changed = new List<int>();
         foreach (var input in inputs)
         {
            cancellationToken.ThrowIfCancellationRequested();
            var current = Evaluate(input, parameters);
            cancellationToken.ThrowIfCancellationRequested();
            var next = proposed.Evaluate(input, proposedParameters ?? parameters);
            if (current.Status != next.Status || !current.Outputs.SequenceEqual(next.Outputs))
               changed.Add(before.Count);
            before.Add(current);
            after.Add(next);
         }
         return new DecisionImpact<TOutput>(
            new DecisionSimulation<TOutput>(Rows.Select(r => r.Id), before),
            new DecisionSimulation<TOutput>(proposed.Rows.Select(r => r.Id), after), changed);
      }
   }
}
