using System;
using System.Linq;
using GSoulavy.RuleEngine.Json;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class RuleGroupTests
   {
      private readonly IRuleGroupEngine _engine = new RuleEngine.Kernel();

      [Theory]
      [InlineData(3, false)]
      [InlineData(4, true)]
      [InlineData(6, false)]
      [InlineData(7, true)]
      [InlineData(9, false)]
      public void NestedGroupsVoteOncePerChild(int value, bool expected)
      {
         var group = RuleGroup.All(
            RuleGroup.Not(Rule.When("f == 6")),
            RuleGroup.AtLeast(2, Rule.When("f >= @Min"), Rule.When("f < 8"),
               RuleGroup.Any(Rule.When("f == 10"), Rule.When("f == 12"))));
         var parameters = new {Min = 4};
         Assert.Equal(expected, _engine.ValidateGroup(value, group, parameters));
         var report = _engine.ValidateGroupDetailed(value, group, parameters);
         Assert.Equal(expected, report.IsValid);
         Assert.Equal(5, report.Results.Count());
         Assert.Equal(3, report.Children[1].Children.Count);
         Assert.All(report.Results, result => Assert.NotNull(result.RuleId));
      }

      [Fact]
      public void DiagnosticsIncludeSuppressedBranchesAndNeverNegateTechnicalErrors()
      {
         var danger = Rule.When("10 / f > 0");
         var group = RuleGroup.Any(Rule.When("true"), RuleGroup.Not(danger));
         Assert.True(_engine.ValidateGroup(0, group));
         Assert.True(_engine.CheckGroup<int>(group).IsValid);
         var report = _engine.ValidateGroupDetailed(0, group);
         Assert.Equal(ValidationStatus.Error, report.Status);
         Assert.Equal(ValidationStatus.Error, report.Children[1].Status);
         Assert.Equal(RuleErrorStage.Evaluation, report.Results.Last().Error?.Stage);
         Assert.Throws<DivideByZeroException>(() => _engine.ValidateGroup(0, RuleGroup.Not(danger)));
         Assert.False(_engine.ValidateGroup(0, RuleGroup.AtLeast(2, Rule.When("false"), danger)));
         Assert.True(_engine.ValidateGroup(0, RuleGroup.AtLeast(1, Rule.When("true"), danger)));
         Assert.False(_engine.ValidateGroup(0, RuleGroup.All(Rule.When("false"), danger)));
      }

      [Fact]
      public void UnreachableThresholdSkipsRemainingPredicatesAfterAnAbstention()
      {
         var group = RuleGroup.AtLeast(2,
            new RuleCondition(new JsonRule {IsEnabled = false, Expression = "true"}),
            Rule.When("false"), Rule.When("1 / f > 0"));
         Assert.False(_engine.ValidateGroup(0, group));
         Assert.Equal(ValidationStatus.Error, _engine.ValidateGroupDetailed(0, group).Status);
      }

      [Fact]
      public void DisabledAndAdvisoryRulesDoNotCastVotes()
      {
         var disabled = new RuleCondition(new JsonRule {Expression = "invalid >", IsEnabled = false});
         var warning = new RuleCondition(new Rule {Expression = "false", Severity = RuleSeverity.Warning,
            FailureMessage = "Review", Code = "WARN"});
         var skipped = RuleGroup.Not(disabled);
         Assert.False(_engine.ValidateGroup(2, skipped));
         Assert.Equal(ValidationStatus.NoMatchingRules, _engine.ValidateGroupDetailed(2, skipped).Status);
         var advisory = RuleGroup.Not(warning);
         Assert.True(_engine.ValidateGroup(2, advisory));
         var mixed = RuleGroup.AtLeast(2, advisory, skipped, Rule.When("true"));
         var report = _engine.ValidateGroupDetailed(2, mixed);
         Assert.Equal(ValidationStatus.Failed, report.Status);
         Assert.False(_engine.ValidateGroup(2, mixed));
         Assert.Equal("Review", report.Results.First().FailureMessage);
         Assert.Null(report.Children[1].Children[0].Result);
         Assert.False(_engine.ValidateGroup(2, RuleGroup.Any(advisory, Rule.When("false"))));
         Assert.True(_engine.ValidateGroup(2, RuleGroup.All(skipped, Rule.When("true"))));
         var check = _engine.CheckGroup<int>(mixed);
         Assert.True(check.IsCheck);
         Assert.Equal(ValidationStatus.Error, check.Status);
         Assert.Equal(RuleErrorStage.Compilation, check.Results.ElementAt(1).Error?.Stage);
      }

      [Fact]
      public void CapturedGroupsPreserveIdsAndAreIndependentOfLaterEdits()
      {
         var source = new Rule {Key = "Pricing", Expression = "f > 5", Code = "LIMIT"};
         var id = _engine.RegisterRule(source);
         var frozen = RuleGroup.FromEngine(_engine, "PRICING");
         var children = new RuleNode[] {new RuleCondition(source)};
         var explicitGroup = RuleGroup.All(children);
         var copied = RuleGroup.FromRules(new[] {source});
         source.Expression = "false";
         children[0] = Rule.When("false");
         _engine.SetRuleEnabled(id, false);
         foreach (var group in new[] {frozen, explicitGroup, copied})
            Assert.True(_engine.ValidateGroup(6, group));
         var result = Assert.Single(_engine.ValidateGroupDetailed(3, frozen).Results);
         Assert.Equal(id, result.RuleId);
         Assert.Equal("LIMIT", result.Code);
         Assert.False(_engine.ValidateAll(6));
      }

      [Fact]
      public void InvalidGroupsAreRejectedAtConstruction()
      {
         Assert.Throws<ArgumentException>(() => RuleGroup.Any());
         Assert.Throws<ArgumentException>(() => RuleGroup.Not(null!));
         Assert.Throws<ArgumentNullException>(() => RuleGroup.All(null!));
         Assert.Throws<ArgumentOutOfRangeException>(() => RuleGroup.AtLeast(0, Rule.When("true")));
         Assert.Throws<ArgumentOutOfRangeException>(() => RuleGroup.AtLeast(2, Rule.When("true")));
         Assert.Throws<ArgumentException>(() => Rule.When(" "));
      }
   }
}
