using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class ProposedRuleTests
   {
      private readonly IParameterizedRuleEngine _engine = new RuleEngine.Kernel();

      [Fact]
      public void PreviewCollectsEveryCompilationErrorWithoutActivatingOrExecutingRules()
      {
         var old = _engine.RegisterRule(new Rule {Expression = "false"});
         var candidates = new[]
         {
            new Rule {Code = "DIVIDE", Expression = "10 / f > 1"},
            new Rule {Code = "SYNTAX", Expression = "f >", Severity = RuleSeverity.Warning},
            new Rule {Code = "TYPE", Expression = "f + 1"},
            new Rule {Code = "MISSING", Expression = "f > @Limit"}
         };
         var report = _engine.CheckProposedRules<int>(candidates);
         Assert.Equal(ValidationMode.Check, report.Mode);
         Assert.Equal(ValidationStatus.Error, report.Status);
         Assert.Equal(1, report.PassedCount);
         Assert.Equal(3, report.ErrorCount);
         Assert.Equal(candidates.Select(c => c.Code), report.Results.Select(r => r.Code));
         Assert.All(report.Results.Skip(1), r => Assert.Equal(RuleErrorStage.Compilation, r.Error?.Stage));
         Assert.Equal(old, Assert.Single(_engine.GetRules()).Id);

         Assert.False(_engine.TryReplaceRules<int>(candidates, out var rejected, new {Limit = 3}));
         Assert.Equal(2, rejected.ErrorCount);
         Assert.Equal(old, Assert.Single(_engine.GetRules()).Id);
         Assert.False(_engine.ValidateAll(0));
      }

      [Fact]
      public void CheckedReplacementPublishesExactlyTheReviewedSnapshotAndReusesCompilation()
      {
         var old = _engine.RegisterRule(new Rule {Expression = "false"});
         var input = new Rule {Code = "LIMIT", Key = "Test", Expression = "f >= @Min", FailureMessage = "Too low"};
         var calls = 0;
         IEnumerable<IRule> ReadOnce()
         {
            Assert.Equal(1, ++calls);
            yield return input;
            input.Expression = "broken >";
            input.Code = "changed";
         }

         Assert.True(_engine.TryReplaceRules<int>(ReadOnce(), out var check, new {Min = 10}));
         var rule = Assert.Single(_engine.GetRules());
         Assert.NotEqual(old, rule.Id);
         Assert.Equal(Assert.Single(check.Results).RuleId, rule.Id);
         Assert.Equal("LIMIT", rule.Code);
         Assert.Equal("f >= @Min", rule.Expression);
         Assert.True(rule.IsEnabled);
         var report = _engine.ValidateAllDetailed(10, "test", new {Min = 11});
         var result = Assert.Single(report.Failures);
         Assert.True(result.CacheHit);
         Assert.Equal("Too low", result.FailureMessage);
         Assert.True(_engine.ValidateAll(10, "test", new {Min = 10}));
      }

      [Fact]
      public void EmptyInvalidAndInterruptedBatchesLeaveLiveRulesUntouched()
      {
         var old = _engine.RegisterRule(new Rule {Expression = "true"});
         Assert.False(_engine.TryReplaceRules<int>(Array.Empty<IRule>(), out var report));
         Assert.Equal(ValidationStatus.NoMatchingRules, report.Status);
         Assert.Throws<ArgumentNullException>(() => _engine.CheckProposedRules<int>(null!));
         Assert.Throws<ArgumentException>(() => _engine.TryReplaceRules<int>(new[] {new Rule()}, out _));
         Assert.Throws<OperationCanceledException>(() => _engine.TryReplaceRules<int>(Interrupted(), out _));
         Assert.Equal(old, Assert.Single(_engine.GetRules()).Id);

         static IEnumerable<IRule> Interrupted()
         {
            yield return new Rule {Expression = "false"};
            throw new OperationCanceledException();
         }
      }

      [Fact]
      public void AValidPreviewCannotBypassRecheckingChangedInputOrActivateMissingParameters()
      {
         var original = _engine.RegisterRule(new Rule {Expression = "true"});
         var proposal = new[] {new Rule {Expression = "f > @Min", Severity = RuleSeverity.Warning}};
         var preview = _engine.CheckProposedRules<int>(proposal, new {Min = 10});
         Assert.True(preview.IsValid);
         Assert.Equal(original, Assert.Single(_engine.GetRules()).Id);
         Assert.False(_engine.TryReplaceRules<int>(proposal, out var missing));
         Assert.Equal(ValidationStatus.Error, missing.Status);
         proposal[0].Expression = "f >";
         Assert.False(_engine.TryReplaceRules<int>(proposal, out var changed, new {Min = 10}));
         Assert.Equal(ValidationStatus.Error, changed.Status);
         Assert.Equal(original, Assert.Single(_engine.GetRules()).Id);
      }

      [Fact]
      public async Task ReadersSeeTheOldSetUntilTheWholeProposalIsReady()
      {
         _engine.AddRule(new Rule {Expression = "false"});
         using var started = new ManualResetEventSlim();
         using var resume = new ManualResetEventSlim();
         var cancellation = TestContext.Current.CancellationToken;
         IEnumerable<IRule> Candidates()
         {
            yield return new Rule {Expression = "true"};
            started.Set();
            Assert.True(resume.Wait(TimeSpan.FromSeconds(10), cancellation));
            yield return new Rule {Expression = "f > 0"};
         }

         var update = Task.Run(() => _engine.TryReplaceRules<int>(Candidates(), out _), cancellation);
         try
         {
            Assert.True(started.Wait(TimeSpan.FromSeconds(10), cancellation));
            Assert.False(_engine.ValidateAny(1));
            Assert.Equal("false", Assert.Single(_engine.GetRules()).Expression);
         }
         finally
         {
            resume.Set();
         }
         Assert.True(await update);
         Assert.Equal(2, _engine.RuleCount);
         Assert.True(_engine.ValidateAll(1));
      }
   }
}
