using System;
using System.Linq.Dynamic.Core.Exceptions;
using System.Threading.Tasks;
using GSoulavy.RuleEngine.Tests.Models;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class CompiledExpressionTests
   {
      [Fact]
      public void EqualExpressionTextReusesTheDelegateAndReadsTheCurrentFact()
      {
         var kernel = new RuleEngine.Kernel();
         const string rule = "f.Age >= 18";
         Func<Person, bool> adult = kernel.Compile<Person, bool>(rule);
         var person = new Person {Age = 17};

         Assert.Same(adult, kernel.Compile<Person, bool>(new string(rule.ToCharArray())));
         Assert.False(adult(person));
         person.Age = 18;
         Assert.True(adult(person));
         Assert.False(adult(new Person {Age = 16}));
      }

      [Fact]
      public void FactAndResultTypesArePartOfTheCacheKey()
      {
         var kernel = new RuleEngine.Kernel();
         const string rule = "f + 1";
         var increment = kernel.Compile<int, int>(rule);

         Assert.Equal(3, increment(2));
         Assert.Equal(4L, kernel.Evaluate<int, long>(3, rule));
         Assert.Equal(5L, kernel.Evaluate<long, long>(4L, rule));
         Assert.Same(increment, kernel.Compile<int, int>(rule));
      }

      [Fact]
      public void CaseDifferencesInStringLiteralsAreSignificant()
      {
         var kernel = new RuleEngine.Kernel();

         Assert.True(kernel.Validate("A", "f == \"A\""));
         Assert.False(kernel.Validate("A", "f == \"a\""));
      }

      [Fact]
      public void RuleKeysSelectRegistrationsButDoNotBindCompiledDelegatesToThem()
      {
         var kernel = new RuleEngine.Kernel();
         var rule = new Rule {Key = "check", Expression = "f > 0"};
         kernel.AddRule(rule);
         Assert.True(kernel.ValidateAll(1, "check"));
         Assert.False(kernel.ValidateAny(-1, "check"));

         kernel.RemoveRule(rule);
         Assert.False(kernel.ValidateAny(1, "check"));
         rule.Expression = "f < 0";
         kernel.AddRule(rule);
         Assert.False(kernel.ValidateAll(1, "check"));
         Assert.True(kernel.ValidateAny(-1, "check"));
      }

      [Fact]
      public void ValidationRefreshesRecencyAndEvictionLeavesExistingDelegatesUsable()
      {
         var kernel = new RuleEngine.Kernel(expressionCacheCapacity: 2);
         const string rule = "f > 0";
         var positive = kernel.Compile<int, bool>(rule);
         var negative = kernel.Compile<int, bool>("f < 0");

         kernel.AddRule(new Rule {Expression = rule});
         Assert.True(kernel.ValidateAll(1));
         Assert.True(kernel.Validate(0, "f == 0"));

         Assert.Same(positive, kernel.Compile<int, bool>(rule));
         Assert.NotSame(negative, kernel.Compile<int, bool>("f < 0"));
         Assert.True(negative(-1));
      }

      [Fact]
      public void KernelsOwnIndependentCaches()
      {
         var first = new RuleEngine.Kernel();
         var second = new RuleEngine.Kernel();

         Assert.NotSame(first.Compile<int, int>("f"), second.Compile<int, int>("f"));
      }

      [Theory]
      [InlineData(0)]
      [InlineData(-1)]
      public void CapacityMustBePositive(int capacity)
      {
         Assert.Throws<ArgumentOutOfRangeException>("expressionCacheCapacity", () => new RuleEngine.Kernel(capacity));
      }

      [Fact]
      public void FailedCompilationsAreRetriedAndDoNotEvictValidDelegates()
      {
         var kernel = new RuleEngine.Kernel(expressionCacheCapacity: 1);
         var valid = kernel.Compile<int, bool>("f > 0");

         var first = Assert.Throws<ParseException>(() => kernel.Compile<int, bool>("f >"));
         var second = Assert.Throws<ParseException>(() => kernel.Compile<int, bool>("f >"));

         Assert.NotSame(first, second);
         Assert.Same(valid, kernel.Compile<int, bool>("f > 0"));
      }

      [Fact]
      public void RuntimeErrorsPropagateDirectlyAndDoNotInvalidateTheDelegate()
      {
         var kernel = new RuleEngine.Kernel();
         const string rule = "10 / f";
         var divide = kernel.Compile<int, int>(rule);

         Assert.Throws<DivideByZeroException>(() => kernel.Evaluate<int, int>(0, rule));
         Assert.Equal(5, kernel.Evaluate<int, int>(2, rule));
         Assert.Same(divide, kernel.Compile<int, int>(rule));
      }

      [Fact]
      public void ConcurrentCallersShareOneDelegateAndEvaluateIndependentFacts()
      {
         var kernel = new RuleEngine.Kernel();
         const string rule = "f + 1";
         var delegates = new Func<int, int>[64];
         var results = new int[delegates.Length];

         Parallel.For(0, delegates.Length, i =>
         {
            delegates[i] = kernel.Compile<int, int>(rule);
            results[i] = kernel.Evaluate<int, int>(i, rule);
         });

         for (var i = 0; i < results.Length; i++)
         {
            Assert.Same(delegates[0], delegates[i]);
            Assert.Equal(i + 1, results[i]);
         }
      }

      [Fact]
      public void ConcurrentEvictionAndParseFailuresKeepResultsBoundToTheRightExpression()
      {
         var kernel = new RuleEngine.Kernel(expressionCacheCapacity: 2);
         var rules = new[] {"f + 1", "f + 2", "f + 3", "f + 4"};
         var results = new int[100];

         Parallel.For(0, results.Length, i =>
         {
            if (i % 5 == 0)
               Assert.Throws<ParseException>(() => kernel.Compile<int, int>("f +"));

            results[i] = kernel.Evaluate<int, int>(i, rules[i % rules.Length]);
         });

         for (var i = 0; i < results.Length; i++)
            Assert.Equal(i + (i % rules.Length) + 1, results[i]);
      }
   }
}
