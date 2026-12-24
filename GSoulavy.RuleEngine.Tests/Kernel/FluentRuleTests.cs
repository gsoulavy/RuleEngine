using System;
using System.Linq;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class FluentRuleTests
   {
      public sealed record Applicant(int Age, int Income);

      [Fact]
      public void MixedDefinitionsPreserveMetadataAndOnlyCacheExpressions()
      {
         var engine = new RuleEngine.Kernel();
         var rules = RuleSet.For<Applicant>(engine)
            .Rule("AGE").When(a => a.Age >= 18).WithKey("Eligibility")
               .WithName("Adult").WithMessage("Must be 18")
            .Rule("INCOME").When("income >= @Min").WithSeverity(RuleSeverity.Warning)
            .Rule("FUTURE").When(_ => false).Enabled(false)
            .AddGroup(RuleGroup.Any(Rule.When<Applicant>(a => a.Income > 0), Rule.When("Age >= 65")))
            .Build();

         Assert.True(rules.Check(new {Min = 5}).IsValid);
         Assert.Equal(2, engine.GetCacheStatistics().Count);
         Assert.Equal(0, engine.RuleCount);
         Assert.True(rules.Validate(new Applicant(18, 3), new {Min = 5}));
         var report = rules.ValidateDetailed(new Applicant(17, 3), new {Min = 5});
         Assert.False(report.IsValid);
         Assert.Equal(4, report.Results.Count());
         var age = report.Results.First();
         Assert.Equal("AGE", age.Code);
         Assert.Equal("Eligibility", age.Key);
         Assert.Equal("Adult", age.Name);
         Assert.Equal("Must be 18", age.FailureMessage);
         Assert.False(age.CacheHit);
         Assert.True(report.Results.ElementAt(1).CacheHit);
         Assert.Equal(RuleSeverity.Warning, report.Results.ElementAt(1).Severity);
         Assert.Equal(ValidationStatus.NoMatchingRules, report.Children[2].Status);
         Assert.False(rules.Check().IsValid);
      }

      [Fact]
      public void BuiltDefinitionsAreIndependentAndSupportMultipleRootOperators()
      {
         var builder = RuleSet.For<int>().Rule("A").When(x => x > 0);
         var original = builder.Build();
         builder.Rule("B").When("false");
         Assert.True(original.Validate(1));
         Assert.False(builder.Build().Validate(1));
         Assert.True(builder.BuildAny().Validate(1));
         Assert.False(builder.BuildAtLeast(2).Validate(1));
         Assert.Single(original.Root.Children);
      }

      [Fact]
      public void CheckDoesNotRunPredicatesAndTechnicalErrorsRetainTheirStage()
      {
         var calls = 0;
         var rules = RuleSet.For<int>().Rule("FAIL").When(value =>
         {
            calls++;
            throw new InvalidOperationException("sample");
         }).Build();
         Assert.True(rules.Check().IsValid);
         Assert.Equal(0, calls);
         var failure = Assert.Single(rules.ValidateDetailed(0).Results);
         Assert.Equal(RuleErrorStage.Evaluation, failure.Error?.Stage);
         Assert.Equal("sample", failure.Error?.Message);
         Assert.Equal(1, calls);
         Assert.Throws<InvalidOperationException>(() => rules.Validate(0));
         var incompatible = new RuleSet<string>(rules.Root);
         Assert.Equal(RuleErrorStage.Compilation, Assert.Single(incompatible.Check().Results).Error?.Stage);
         Assert.Throws<ArgumentException>(() => incompatible.Validate("text"));
         Assert.Equal(2, calls);
      }

      [Fact]
      public void InvalidFluentSequencesFailEarly()
      {
         Assert.Throws<ArgumentException>(() => RuleSet.For<int>().Rule(" "));
         Assert.Throws<InvalidOperationException>(() => RuleSet.For<int>().When("true"));
         Assert.Throws<InvalidOperationException>(() => RuleSet.For<int>().Rule("A").Build());
         Assert.Throws<InvalidOperationException>(() => RuleSet.For<int>().Rule("A").When("true").When(x => x > 0));
         Assert.Throws<ArgumentNullException>(() => Rule.When<int>(null!));
         Assert.Throws<ArgumentException>(() => RuleSet.For<int>().Rule("A").When("  "));
         Assert.Throws<ArgumentException>(() => RuleSet.For<int>().Rule("A").When("true")
            .WithSeverity((RuleSeverity)44).Build());
      }
   }
}
