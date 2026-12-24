using System;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class RuleRegistrationTests
   {
      private readonly RuleEngine.Kernel _kernel = new RuleEngine.Kernel();

      [Fact]
      public void EditsDoNotChangeTheRegisteredRuleOrPreventItsRemoval()
      {
         var rule = new Rule {Key = "original", Expression = "f > 0"};
         _kernel.AddRule(rule);
         rule.Key = "edited";
         rule.Expression = "f < 0";

         Assert.True(_kernel.ValidateAny(1, "original"));
         Assert.False(_kernel.ValidateAny(-1, "edited"));
         _kernel.RemoveRule(rule);
         Assert.False(_kernel.ValidateAny(1));
      }

      [Fact]
      public void BulkRemovalPrefersTheRegisteredInstanceOverAnotherRuleWithTheEditedValues()
      {
         var first = new Rule {Key = "first", Expression = "true"};
         var second = new Rule {Key = "second", Expression = "true"};
         _kernel.AddRules(new[] {first, second});
         second.Key = first.Key;

         _kernel.RemoveRules(new[] {second});

         Assert.True(_kernel.ValidateAny(1, "first"));
         Assert.False(_kernel.ValidateAny(1, "second"));
      }

      [Fact]
      public void RemovingAnEquivalentRuleRemovesOneRegistrationAtATime()
      {
         var rule = new Rule {Key = "positive", Expression = "f > 0"};
         _kernel.AddRules(new[] {rule, rule});

         _kernel.RemoveRule(new Rule {Key = "positive", Expression = "f > 0"});
         Assert.True(_kernel.ValidateAny(1));
         _kernel.RemoveRule(rule);
         Assert.False(_kernel.ValidateAny(1));
      }

      [Fact]
      public void NullRulesAndCollectionsAreRejected()
      {
         Assert.Throws<ArgumentNullException>("rule", () => _kernel.AddRule(null!));
         Assert.Throws<ArgumentNullException>("rule", () => _kernel.RemoveRule(null!));
         Assert.Throws<ArgumentNullException>("rules", () => _kernel.AddRules(null!));
         Assert.Throws<ArgumentNullException>("rules", () => _kernel.RemoveRules(null!));
      }

      [Theory]
      [InlineData(null)]
      [InlineData("")]
      [InlineData("  ")]
      public void MissingExpressionIsRejectedBeforeRegistration(string? expression)
      {
         Assert.Throws<ArgumentException>("rule", () => _kernel.AddRule(new Rule {Expression = expression!}));
         Assert.False(_kernel.ValidateAny(1));
      }

      [Fact]
      public void InvalidBatchesDoNotApplyPartialChanges()
      {
         var valid = new Rule {Expression = "true"};
         var withNull = new[] {valid, null!};

         Assert.Throws<ArgumentException>("rules", () => _kernel.AddRules(withNull));
         Assert.Throws<ArgumentException>("rules", () => _kernel.AddRules(new[] {valid, new Rule()}));
         Assert.False(_kernel.ValidateAny(1));

         _kernel.AddRule(valid);
         Assert.Throws<ArgumentException>("rules", () => _kernel.RemoveRules(withNull));
         Assert.True(_kernel.ValidateAny(1));
      }
   }
}
