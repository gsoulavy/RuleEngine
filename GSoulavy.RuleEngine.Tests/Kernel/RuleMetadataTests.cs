using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class RuleMetadataTests
   {
      private readonly IRuleEngine _engine = new RuleEngine.Kernel();

      [Fact]
      public void RegistrationSnapshotsMetadataAndOnlyFalsePredicatesReturnFailureMessages()
      {
         var source = new Rule
         {
            Key = "eligibility", Code = "AGE", Name = "Minimum age",
            Expression = "f >= 18", FailureMessage = "Must be at least 18.", Severity = RuleSeverity.Warning
         };
         var id = _engine.RegisterRule(source);
         source.Code = source.Name = source.FailureMessage = "edited";
         source.Severity = RuleSeverity.Error;
         _engine.SetRuleEnabled(id, false);
         var original = Assert.Single(_engine.GetRules());
         Assert.Equal("AGE", original.Code);
         Assert.Equal("Minimum age", original.Name);
         Assert.Equal("Must be at least 18.", original.FailureMessage);
         Assert.Equal(RuleSeverity.Warning, original.Severity);
         Assert.Empty(_engine.ValidateAllDetailed(17).Results);
         Assert.Null(Assert.Single(_engine.CheckRules<int>().Results).FailureMessage);

         _engine.SetRuleEnabled(id, true);
         var report = _engine.ValidateAllDetailed(17);
         var failed = Assert.Single(report.Failures);
         Assert.True(report.IsValid);
         Assert.False(failed.IsValid);
         Assert.Equal(ValidationStatus.Failed, failed.Status);
         Assert.Null(failed.Error);
         Assert.Equal("Minimum age", failed.Name);
         Assert.Equal("AGE", failed.Code);
         Assert.Equal("Must be at least 18.", failed.FailureMessage);
         Assert.Equal(RuleSeverity.Warning, failed.Severity);
         Assert.Throws<NotSupportedException>(() => ((IList<RuleResult>)report.Failures).Clear());
         Assert.Null(Assert.Single(_engine.ValidateAllDetailed(18).Results).FailureMessage);

         Assert.True(_engine.UpdateRule(id, new Rule {Code = "AGE", Name = "Adult", Expression = "f >= 21"}));
         var updated = Assert.Single(_engine.GetRules());
         Assert.Equal(id, updated.Id);
         Assert.Equal("AGE", updated.Code);
         Assert.Equal("Adult", updated.Name);
         Assert.Equal(RuleSeverity.Error, updated.Severity);
         Assert.Null(updated.FailureMessage);
         Assert.False(_engine.ValidateAll(18));
         Assert.Equal("Minimum age", failed.Name);
         Assert.False(original.IsEnabled);
      }

      [Theory]
      [InlineData(RuleSeverity.Warning)]
      [InlineData(RuleSeverity.Information)]
      public void AdvisoryFailuresDoNotBlockAndAdvisoryPassesCannotSatisfyRequiredRules(RuleSeverity severity)
      {
         _engine.AddRule(new Rule {Severity = severity, Expression = "f < 0", Code = "ADVICE"});
         AssertDecision(0, true, true);
         _engine.AddRule(new Rule {Expression = "f > 0", Code = "POSITIVE"});
         AssertDecision(-1, false, false);
         AssertDecision(0, false, false);
         AssertDecision(1, true, true);
         _engine.AddRule(new Rule {Expression = "f == 0", Code = "ZERO"});
         AssertDecision(0, false, true);
         var report = _engine.ValidateAnyDetailed(0);
         Assert.Equal(1, report.PassedCount);
         Assert.Equal(2, report.FailedCount);
         Assert.Equal(0, report.ErrorCount);
         Assert.Equal(new[] {"ADVICE", "POSITIVE"}, report.Failures.Select(x => x.Code));

         void AssertDecision(int fact, bool all, bool any)
         {
            Assert.Equal(all, _engine.ValidateAll(fact));
            Assert.Equal(all, _engine.ValidateAllDetailed(fact).IsValid);
            Assert.Equal(any, _engine.ValidateAny(fact));
            Assert.Equal(any, _engine.ValidateAnyDetailed(fact).IsValid);
         }
      }

      [Fact]
      public void AdvisoryTechnicalErrorsStillFailTheReportAndDoNotUseBusinessMessages()
      {
         _engine.AddRule(new Rule {Expression = "1 / f > 0", FailureMessage = "Business failure", Severity = RuleSeverity.Information});
         _engine.AddRule(new Rule {Expression = "true"});
         var result = _engine.ValidateAnyDetailed(0);
         Assert.Equal(ValidationStatus.Error, result.Status);
         Assert.Empty(result.Failures);
         Assert.Null(result.Results[0].FailureMessage);
         Assert.Equal(RuleErrorStage.Evaluation, result.Results[0].Error?.Stage);
         Assert.Throws<DivideByZeroException>(() => _engine.ValidateAny(0));
      }

      [Fact]
      public void LegacyAndCustomRuleModelsCanCoexist()
      {
         _engine.AddRules(new IRule[] {new LegacyRule(), new CustomRule()});
         var report = _engine.ValidateAllDetailed(0);
         Assert.False(report.IsValid);
         var legacy = report.Results[0];
         Assert.Null(legacy.Code);
         Assert.Null(legacy.Name);
         Assert.Null(legacy.FailureMessage);
         Assert.Equal(RuleSeverity.Error, legacy.Severity);
         var custom = report.Results[1];
         Assert.Equal("CUSTOM", custom.Code);
         Assert.Equal("Custom name", custom.Name);
         Assert.Equal("Custom failure", custom.FailureMessage);
         Assert.Equal(RuleSeverity.Information, custom.Severity);
         Assert.True(custom.CacheHit);
      }

      [Fact]
      public void UnknownSeverityCannotSilentlyMakeARuleAdvisory()
      {
         var bad = new Rule {Severity = (RuleSeverity)42, Expression = "false"};
         Assert.Throws<ArgumentException>(() => _engine.AddRules(new[] {new Rule {Expression = "true"}, bad}));
         Assert.Equal(0, _engine.RuleCount);
      }

      private class LegacyRule : IRule
      {
         public string? Key { get; set; }
         public string Expression { get; set; } = "false";
      }

      private sealed class CustomRule : LegacyRule, IRuleMetadata
      {
         public string Code => "CUSTOM";
         public string Name => "Custom name";
         public string FailureMessage => "Custom failure";
         public RuleSeverity Severity => RuleSeverity.Information;
      }
   }
}
