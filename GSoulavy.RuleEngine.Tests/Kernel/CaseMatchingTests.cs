using System;
using System.Linq;
using GSoulavy.RuleEngine.Tests.Models;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class CaseMatchingTests
   {
      [Theory]
      [InlineData("Income >= 30000")]
      [InlineData("income >= 30000")]
      [InlineData("INCOME >= 30000")]
      [InlineData("f.Income >= 30000")]
      [InlineData("F.income >= 30000")]
      [InlineData("age >= 18 && f.InCoMe >= 30000")]
      public void PropertyNamesWorkWithOrWithoutAParameterPrefix(string expression)
      {
         var engine = new RuleEngine.Kernel();
         engine.AddRule(new Rule {Key = "Eligibility", Expression = expression});

         Assert.True(engine.CheckRules<Person>("ELIGIBILITY").IsValid);
         Assert.False(engine.ValidateAny(new Person {Age = 18, Income = 29999}, "eligibility"));
         Assert.True(engine.ValidateAll(new Person {Age = 18, Income = 30000}, "eligibility"));
         Assert.True(engine.Validate(new Person {Age = 18, Income = 30001}, expression));
         Assert.Equal(expression, Assert.Single(engine.GetRules("eligibility")).Expression);
      }

      [Fact]
      public void DefaultMatchingGroupsKeysAndPreservesOriginalSpelling()
      {
         var engine = new RuleEngine.Kernel(expressionCacheCapacity: 8);
         engine.AddRule(new Rule {Key = "Eligibility", Expression = "age >= 18"});
         engine.AddRule(new Rule {Key = "eligibility", Expression = "income >= 30000"});
         var applicant = new Person {Age = 17, Income = 42000};

         Assert.False(engine.ValidateAll(applicant, "eligibility"));
         Assert.True(engine.ValidateAny(applicant, "Eligibility"));
         var report = engine.ValidateAnyDetailed(applicant, "ELIGIBILITY");
         Assert.Equal("ELIGIBILITY", report.Key);
         Assert.Equal(new[] {"Eligibility", "eligibility"}, report.Results.Select(r => r.Key));
         Assert.Equal(2, engine.CheckRules<Person>("ELIGIBILITY").MatchedCount);
      }

      [Fact]
      public void StrictKeysAreLocalToTheKernelAndDoNotAffectProperties()
      {
         var strict = new RuleEngine.Kernel(caseSensitiveRuleKeys: true, expressionCacheCapacity: 4);
         var standard = new RuleEngine.Kernel();
         var rule = new Rule {Key = "Adult", Expression = "aGe >= 18"};
         var person = new Person {Age = 18};
         strict.AddRule(rule);
         standard.AddRule(rule);

         Assert.True(strict.ValidateAll(person, "Adult"));
         Assert.False(strict.ValidateAll(person, "adult"));
         Assert.False(strict.ValidateAny(person, "adult"));
         Assert.Empty(strict.GetRules("adult"));
         Assert.Equal(ValidationStatus.NoMatchingRules, strict.ValidateAnyDetailed(person, "adult").Status);
         Assert.Equal(ValidationStatus.NoMatchingRules, strict.CheckRules<Person>("adult").Status);
         Assert.True(standard.ValidateAll(person, "adult"));
         Assert.Equal(4, strict.GetCacheStatistics().Capacity);

         strict.AddRule(new Rule {Key = "adult", Expression = "false"});
         Assert.True(strict.ValidateAllDetailed(person, "Adult").IsValid);
         Assert.Equal(1, strict.RemoveRulesByKey("adult"));
         Assert.Equal("Adult", Assert.Single(strict.GetRules()).Key);
      }

      [Theory]
      [InlineData(false)]
      [InlineData(true)]
      public void RemovalByValueComparesKeysByPolicyAndExpressionsExactly(bool caseSensitive)
      {
         var engine = new RuleEngine.Kernel(caseSensitiveRuleKeys: caseSensitive);
         engine.AddRule(new Rule {Key = "Name", Expression = "name == \"Sam\""});
         engine.RemoveRule(new Rule {Expression = "name == \"Sam\""});
         engine.RemoveRule(new Rule {Key = "Name", Expression = "name == \"sam\""});
         Assert.Single(engine.GetRules());

         engine.RemoveRules(new[] {new Rule {Key = "NAME", Expression = "name == \"Sam\""}});
         Assert.Equal(caseSensitive ? 1 : 0, engine.RuleCount);
      }

      [Fact]
      public void ExpressionsAndLiteralsAreNeverRewritten()
      {
         var engine = new RuleEngine.Kernel();
         var fact = new Person {Name = "f.Sam"};
         Assert.True(engine.Validate(fact, "name == \"f.Sam\""));
         Assert.False(engine.Validate(fact, "name == \"f.sam\""));
         Assert.False(engine.Validate(fact, "name == \"Sam\""));

         Func<Person, string?> getName = engine.Compile<Person, string?>("name");
         Assert.Equal("f.Sam", getName(fact));
         Assert.NotSame(getName, engine.Compile<Person, string?>("Name"));
         Assert.NotSame(getName, engine.Compile<Person, string?>("f.Name"));
         Assert.Same(getName, engine.Compile<Person, string?>("name"));
      }
   }
}
