using System;
using System.Collections.Generic;

namespace GSoulavy.RuleEngine.DecisionTables
{
   public enum DecisionStatus { Matched, NoMatch, Defaulted, Conflict, Error }

   public sealed class DecisionRowResult
   {
      public string Id { get; }
      public DecisionStatus Status { get; }
      public TimeSpan Elapsed { get; }

      internal DecisionRowResult(string id, DecisionStatus status, TimeSpan elapsed)
      {
         Id = id;
         Status = status;
         Elapsed = elapsed;
      }
   }

   /// <summary>MatchedRows and EvaluatedRows follow declaration order, even for priority decisions.</summary>
   public sealed class DecisionResult<TOutput>
   {
      public string Name { get; }
      public string? Version { get; }
      public HitPolicy HitPolicy { get; }
      public DecisionStatus Status { get; }
      public bool HasOutput => Outputs.Count != 0;
      public TOutput Output => Outputs.Count == 1 ? Outputs[0] :
         throw new InvalidOperationException("Expected exactly one output. Check Status and Outputs.Count.");
      public IReadOnlyList<TOutput> Outputs { get; }
      public IReadOnlyList<string> MatchedRows { get; }
      public IReadOnlyList<DecisionRowResult> EvaluatedRows { get; }
      public string? Diagnostic { get; }
      public TimeSpan Elapsed { get; }

      internal DecisionResult(string name, string? version, HitPolicy policy, DecisionStatus status,
         TOutput[] outputs, string[] matchedRows, List<DecisionRowResult>? evaluatedRows,
         string? diagnostic, TimeSpan elapsed)
      {
         Name = name;
         Version = version;
         HitPolicy = policy;
         Status = status;
         Outputs = Array.AsReadOnly(outputs);
         MatchedRows = Array.AsReadOnly(matchedRows);
         EvaluatedRows = evaluatedRows == null ? (IReadOnlyList<DecisionRowResult>)Array.Empty<DecisionRowResult>()
            : evaluatedRows.AsReadOnly();
         Diagnostic = diagnostic;
         Elapsed = elapsed;
      }
   }
}
