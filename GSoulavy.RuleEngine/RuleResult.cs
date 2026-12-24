using System;
using System.Linq.Dynamic.Core.Exceptions;

namespace GSoulavy.RuleEngine
{
   /// <summary>One rule's outcome. A direct expression has no registration ID or key.</summary>
   public sealed class RuleResult
   {
      public Guid? RuleId { get; }
      public string? Key { get; }
      public string Expression { get; }
      public ValidationStatus Status { get; }
      public bool IsValid => Status == ValidationStatus.Passed;
      public RuleError? Error { get; }
      public TimeSpan Elapsed { get; }
      public bool CacheHit { get; }

      internal RuleResult(RuleInfo? rule, string expression, bool passed, RuleError? error,
         TimeSpan elapsed, bool cacheHit)
      {
         RuleId = rule?.Id;
         Key = rule?.Key;
         Expression = expression;
         Error = error;
         Status = error != null ? ValidationStatus.Error :
            passed ? ValidationStatus.Passed : ValidationStatus.Failed;
         Elapsed = elapsed;
         CacheHit = cacheHit;
      }
   }

   public enum RuleErrorStage
   {
      Compilation,
      Evaluation
   }

   /// <summary>Describes the failure without retaining the exception or the fact.</summary>
   public sealed class RuleError
   {
      public RuleErrorStage Stage { get; }
      public string ExceptionType { get; }
      public string Message { get; }
      public int? Position { get; }

      internal RuleError(RuleErrorStage stage, Exception exception)
      {
         Stage = stage;
         ExceptionType = exception.GetType().FullName ?? exception.GetType().Name;
         Message = exception.Message;
         if (stage == RuleErrorStage.Compilation && exception is ParseException parse && parse.Position >= 0)
            Position = parse.Position;
      }
   }
}
