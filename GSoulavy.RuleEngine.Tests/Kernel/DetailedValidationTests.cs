using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core.Exceptions;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class DetailedValidationTests
   {
      private readonly IRuleEngine _engine = new RuleEngine.Kernel();

      [Fact]
      public void DirectValidationSeparatesFalseFromAnEvaluationError()
      {
         const string expression = "10 / f > 1";
         var failed = _engine.ValidateDetailed(20, expression);
         var result = Assert.Single(failed.Results);

         Assert.Equal(ValidationMode.Single, failed.Mode);
         Assert.Equal(ValidationStatus.Failed, failed.Status);
         Assert.False(failed.HasErrors);
         Assert.Null(result.RuleId);
         Assert.Null(result.Key);
         Assert.Null(result.Error);
         Assert.Equal(expression, result.Expression);
         Assert.False(result.CacheHit);
         Assert.True(result.Elapsed >= TimeSpan.Zero);

         var error = _engine.ValidateDetailed(0, expression);
         var diagnostic = Assert.Single(error.Results);
         Assert.True(diagnostic.CacheHit);
         Assert.False(error.IsValid);
         Assert.Equal(ValidationStatus.Error, error.Status);
         Assert.NotNull(diagnostic.Error);
         Assert.Equal(RuleErrorStage.Evaluation, diagnostic.Error.Stage);
         Assert.Equal(typeof(DivideByZeroException).FullName, diagnostic.Error.ExceptionType);
         Assert.Null(diagnostic.Error.Position);
         Assert.Throws<DivideByZeroException>(() => _engine.Validate(0, expression));

         Assert.True(_engine.ValidateDetailed(2, expression).IsValid);
         Assert.Throws<ArgumentNullException>("rule", () => _engine.ValidateDetailed(1, null!));
         Assert.Throws<ArgumentException>("rule", () => _engine.ValidateDetailed(1, " "));
      }

      [Fact]
      public void AllAndAnyReportEveryMatchingRegistrationInOrder()
      {
         var pass = _engine.RegisterRule(new Rule {Key = "a", Expression = "f >= 16"});
         _engine.AddRule(new Rule {Key = "other", Expression = "invalid"});
         var fail = _engine.RegisterRule(new Rule {Key = "A", Expression = "f >= 18"});

         var all = _engine.ValidateAllDetailed(17, "a");
         var any = _engine.ValidateAnyDetailed(17, "a");

         Assert.Equal(ValidationMode.All, all.Mode);
         Assert.Equal(ValidationStatus.Failed, all.Status);
         Assert.Equal(ValidationMode.Any, any.Mode);
         Assert.Equal(ValidationStatus.Passed, any.Status);
         foreach (var report in new[] {all, any})
         {
            Assert.Equal("a", report.Key);
            Assert.Equal(2, report.MatchedCount);
            Assert.Equal(1, report.PassedCount);
            Assert.Equal(1, report.FailedCount);
            Assert.Equal(0, report.ErrorCount);
            Assert.Equal(new Guid?[] {pass, fail}, report.Results.Select(r => r.RuleId));
            Assert.Equal(new[] {"a", "A"}, report.Results.Select(r => r.Key));
            Assert.True(report.Elapsed >= report.Results[0].Elapsed);
         }

         Assert.True(_engine.ValidateAllDetailed(18, "a").IsValid);
         Assert.False(_engine.ValidateAnyDetailed(15, "a").IsValid);
      }

      [Fact]
      public void ErrorsTakePrecedenceWithoutStoppingDetailedValidation()
      {
         _engine.AddRules(new[]
         {
            new Rule {Expression = "true"},
            new Rule {Expression = "f >"},
            new Rule {Expression = "10 / f > 1"},
            new Rule {Expression = "false"}
         });

         Assert.True(_engine.ValidateAny(0));
         var report = _engine.ValidateAnyDetailed(0);

         Assert.Equal(ValidationStatus.Error, report.Status);
         Assert.False(report.IsValid);
         Assert.True(report.HasErrors);
         Assert.Equal(2, report.ErrorCount);
         Assert.Equal(1, report.PassedCount);
         Assert.Equal(1, report.FailedCount);
         var parse = report.Results[1].Error;
         Assert.NotNull(parse);
         Assert.Equal(RuleErrorStage.Compilation, parse.Stage);
         Assert.Equal(typeof(ParseException).FullName, parse.ExceptionType);
         Assert.NotEmpty(parse.Message);
         Assert.True(parse.Position >= 0);
         Assert.Equal(RuleErrorStage.Evaluation, report.Results[2].Error?.Stage);
         Assert.Equal(ValidationStatus.Failed, report.Results[3].Status);
         Assert.Throws<ParseException>(() => _engine.ValidateAll(0));
      }

      [Fact]
      public void EmptyMissingAndDisabledSelectionsAreExplicit()
      {
         var empty = _engine.ValidateAllDetailed(1);
         var id = _engine.RegisterRule(new Rule {Key = "a", Expression = "true"});
         var missing = _engine.ValidateAnyDetailed(1, "missing");
         _engine.SetRuleEnabled(id, false);
         var disabled = _engine.ValidateAllDetailed(1, "a");

         foreach (var report in new[] {empty, missing, disabled})
         {
            Assert.Equal(ValidationStatus.NoMatchingRules, report.Status);
            Assert.False(report.IsValid);
            Assert.False(report.HasErrors);
            Assert.Empty(report.Results);
         }
      }

      [Fact]
      public void CheckRulesCompilesBooleanExpressionsWithoutExecutingThem()
      {
         _engine.AddRule(new Rule {Key = "a", Expression = "10 / f > 1"});
         _engine.AddRule(new Rule {Key = "b", Expression = "false"});
         var invalid = _engine.RegisterRule(new Rule {Key = "b", Expression = "f + 1"});
         _engine.SetRuleEnabled(invalid, false);

         var report = _engine.CheckRules<int>();
         Assert.Equal(ValidationMode.Check, report.Mode);
         Assert.Equal(2, report.PassedCount);
         Assert.Equal(1, report.ErrorCount);
         Assert.Equal(invalid, report.Results[2].RuleId);
         Assert.Equal(RuleErrorStage.Compilation, report.Results[2].Error?.Stage);
         Assert.True(_engine.CheckRules<int>("a").IsValid);
         Assert.True(Assert.Single(_engine.ValidateAllDetailed(1, "a").Results).CacheHit);
         Assert.Equal(ValidationStatus.NoMatchingRules, _engine.CheckRules<int>("missing").Status);
      }

      [Fact]
      public void DetailedValidationPropagatesCancellation()
      {
         var fact = new CallbackFact(() => throw new OperationCanceledException());
         Assert.Throws<OperationCanceledException>(() => _engine.ValidateDetailed(fact, "f.Value"));
      }

      [Fact]
      public void InFlightReportKeepsItsSnapshotEvenIfARuleReplacesTheRegistry()
      {
         _engine.AddRule(new Rule {Expression = "f.Value"});
         var original = _engine.RegisterRule(new Rule {Expression = "false"});
         var fact = new CallbackFact(() =>
         {
            _engine.ReplaceRules(new[] {new Rule {Expression = "true"}});
            return true;
         });

         var report = _engine.ValidateAllDetailed(fact);
         Assert.False(report.IsValid);
         Assert.Equal(original, report.Results[1].RuleId);
         Assert.True(_engine.ValidateAllDetailed(fact).IsValid);
         Assert.Throws<NotSupportedException>(() => ((IList<RuleResult>)report.Results).Clear());
      }

      private sealed class CallbackFact(Func<bool> read)
      {
         public bool Value => read();
      }
   }
}
