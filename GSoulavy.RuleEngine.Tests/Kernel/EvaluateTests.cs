using System;
using System.Linq.Dynamic.Core.Exceptions;
using GSoulavy.RuleEngine.Tests.Models;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class EvaluateTests
   {
      [Fact]
      public void NullableFactsAndResultsAreSupportedWhenDeclared()
      {
         var kernel = new RuleEngine.Kernel();
         var name = kernel.Compile<Person, string?>("f.Name");

         Assert.True(kernel.Validate<Person?>(null, "f == null"));
         Assert.Null(name(new Person()));
         Assert.Equal("Jane", name(new Person {Name = "Jane"}));
      }

      [Fact]
      public void EvaluateUsesTheRequestedResultType()
      {
         var kernel = new RuleEngine.Kernel();
         var fact = new Person {Age = 17, Name = "John"};

         Assert.Equal(17L, kernel.Evaluate<Person, long>(fact, "f.Age"));
         Assert.Equal(17, kernel.Evaluate<Person, object>(fact, "f.Age"));
         Assert.Equal("John", kernel.Evaluate<Person, string>(fact, "f.Name"));
      }

      [Fact]
      public void MissingExpressionsAreRejected()
      {
         var kernel = new RuleEngine.Kernel();

         Assert.Throws<ArgumentNullException>("rule", () => kernel.Validate(1, null!));
         Assert.Throws<ArgumentException>("rule", () => kernel.Evaluate<int, int>(1, "  "));
         Assert.Throws<ArgumentException>("rule", () => kernel.Validate(1, ""));
      }

      [Theory]
      [InlineData("f.Age >")]
      [InlineData("f.Age")]
      public void ValidationRejectsMalformedOrNonBooleanRules(string rule)
      {
         var kernel = new RuleEngine.Kernel();

         Assert.Throws<ParseException>(() => kernel.Validate(new Person(), rule));
      }

      [Theory]
      [InlineData("new (f.Age as Age)")]
      [InlineData("\"System.Int32\"(f.Age)")]
      [InlineData("f.ToString()")]
      public void EvaluationRejectsRestrictedExpressionFeatures(string rule)
      {
         var kernel = new RuleEngine.Kernel();

         Assert.Throws<ParseException>(() => kernel.Evaluate<Person, object>(new Person(), rule));
      }

      [Fact(DisplayName = "Evaluate: false")]
      public void Evaluate_False()
      {
         // Arrange
         const string expression = @"(f.Age > 3 && f.Income > 100000) || f.NumberOfChildren > 5";
         var p = new Person {Age = 37, Income = 45000, NumberOfChildren = 3};
         var ruleEngine = new RuleEngine.Kernel();
         // Act
         var result = ruleEngine.Evaluate<Person, bool>(p, expression);
         // Assert
         Assert.False(result);
      }

      [Fact(DisplayName = "Evaluate: true")]
      public void Evaluate_True()
      {
         // Arrange
         const string expression = @"(f.Age > 3 && f.Income < 50000) || f.NumberOfChildren > 2";
         var p = new Person {Age = 37, Income = 45000, NumberOfChildren = 3};
         var ruleEngine = new RuleEngine.Kernel();
         // Act
         var result = ruleEngine.Evaluate<Person, bool>(p, expression);
         // Assert
         Assert.True(result);
      }
   }
}
