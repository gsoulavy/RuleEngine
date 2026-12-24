using GSoulavy.RuleEngine.Tests.Models;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class RuleSelectionTests
   {
      private readonly RuleEngine.Kernel _kernel = new RuleEngine.Kernel();
      private readonly Person _fact = new Person {Age = 17};

      [Fact]
      public void EmptyKernelNeverPassesValidation()
      {
         Assert.False(_kernel.ValidateAll(_fact));
         Assert.False(_kernel.ValidateAny(_fact));
      }

      [Theory]
      [InlineData("missing")]
      [InlineData("adult ")]
      public void UnmatchedKeyNeverPassesValidation(string key)
      {
         _kernel.AddRule(new Rule {Key = "adult", Expression = "true"});

         Assert.False(_kernel.ValidateAll(_fact, key));
         Assert.False(_kernel.ValidateAny(_fact, key));
      }

      [Fact]
      public void UnkeyedRulesOnlyParticipateInUnfilteredValidation()
      {
         _kernel.AddRules(new[]
         {
            new Rule {Expression = "f.Age >= 18"},
            new Rule {Key = "teen", Expression = "f.Age >= 13"}
         });

         Assert.False(_kernel.ValidateAll(_fact));
         Assert.True(_kernel.ValidateAny(_fact));
         Assert.True(_kernel.ValidateAll(_fact, "teen"));
         Assert.True(_kernel.ValidateAny(_fact, "teen"));
      }

      [Fact]
      public void MultipleRulesWithTheSameKeyParticipateInBothChecks()
      {
         _kernel.AddRules(new[]
         {
            new Rule {Key = "age", Expression = "f.Age >= 18"},
            new Rule {Key = "age", Expression = "f.Age >= 16"}
         });

         Assert.False(_kernel.ValidateAll(_fact, "age"));
         Assert.True(_kernel.ValidateAny(_fact, "age"));
      }

      [Fact]
      public void ValidationStopsOnceTheResultIsKnown()
      {
         _kernel.AddRules(new[]
         {
            new Rule {Key = "all", Expression = "false"},
            new Rule {Key = "all", Expression = "f.MissingProperty"},
            new Rule {Key = "any", Expression = "true"},
            new Rule {Key = "any", Expression = "f.MissingProperty"}
         });

         Assert.False(_kernel.ValidateAll(_fact, "all"));
         Assert.True(_kernel.ValidateAny(_fact, "any"));
      }
   }
}
