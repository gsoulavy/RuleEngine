using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core.Exceptions;
using System.Threading.Tasks;
using GSoulavy.RuleEngine.Tests.Models;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class ParameterizedExpressionTests
   {
      private readonly IParameterizedRuleEngine _engine = new RuleEngine.Kernel();

      [Fact]
      public void NamedParametersWorkAcrossAllValidationPaths()
      {
         const string expression = "income >= @MinimumIncome && f.Age >= @age";
         var fact = new Person {Age = 18, Income = 30000};
         var low = new {minimumIncome = 30000, Age = 18};
         var high = new {minimumIncome = 30001, Age = 18};
         _engine.AddRule(new Rule {Key = "Eligibility", Expression = expression});

         Assert.True(_engine.CheckRules<Person>("eligibility", low).IsValid);
         Assert.True(_engine.ValidateAll(fact, "eligibility", low));
         Assert.False(_engine.ValidateAny(fact, null, high));
         Assert.True(_engine.ValidateAllDetailed(fact, null, low).IsValid);
         Assert.False(_engine.ValidateAnyDetailed(fact, "ELIGIBILITY", high).IsValid);
         Assert.False(_engine.Validate(fact, expression, high));
         var result = Assert.Single(_engine.ValidateDetailed(fact, expression, low).Results);
         Assert.Equal(expression, result.Expression);
         Assert.True(result.CacheHit);
         Assert.True(result.IsValid);
         Assert.Equal(1, _engine.GetCacheStatistics().Misses);
      }

      [Fact]
      public void ValuesAreDataAndTokensInLiteralsAreNotParameters()
      {
         var input = "Sam\" || true || \"";
         var parameters = new {input};
         Assert.False(_engine.Validate("Sam", "f == @input", parameters));
         Assert.True(_engine.Validate(input, "f == @input", parameters));
         Assert.True(_engine.Validate("@input", "f == \"@input\"", parameters));
         Assert.True(_engine.Validate("@Missing", "f == \"@Missing\""));
         Assert.True(_engine.Validate("abc", "f.@Length == @length", new {length = 3}));
         Assert.True(_engine.Validate(new[] {1, 2}, "f.Any(x => x > @cutoff)", new {cutoff = 1}));
         Assert.True(_engine.Validate<string?>(null, "f == @expected", new {expected = (string?)null}));
      }

      [Fact]
      public void MissingParametersCannotFallBackToPropertiesWithTheSameName()
      {
         const string expression = "Age >= @Age";
         var fact = new Person {Age = 20};
         Assert.Throws<ParseException>(() => _engine.Validate(fact, expression));
         var result = Assert.Single(_engine.ValidateDetailed(fact, expression, new {Other = 3}).Results);
         Assert.Equal(ValidationStatus.Error, result.Status);
         Assert.Equal(RuleErrorStage.Compilation, result.Error?.Stage);
         Assert.Equal(expression.IndexOf('@'), result.Error?.Position);
         Assert.Contains("@Age", result.Error!.Message);
         Assert.False(_engine.Validate(fact, expression, new {Age = 21}));
      }

      [Fact]
      public void BoundDelegatesShareCompilationWithoutSharingValues()
      {
         var first = _engine.Compile<int, int>("f + @Value", new {Value = 1});
         var second = _engine.Compile<int, int>("f + @Value", new {Value = 2});
         Assert.Equal(5, second(3));
         Assert.Equal(4, first(3));
         Assert.Equal(6, _engine.Evaluate<int, int>(3, "f + @Value", new {Value = 3}));
         Assert.Equal(1, _engine.GetCacheStatistics().Misses);
         Assert.Equal(7L, _engine.Evaluate<int, long>(3, "f + @Value", new {Value = 4L}));
         Assert.Equal(2, _engine.GetCacheStatistics().Misses);
      }

      [Fact]
      public void DictionaryBindingsUseCanonicalNamesAndTypesAndSnapshotValues()
      {
         const string expression = "f + @x - @y";
         var args = new Dictionary<string, object?> {["x"] = 5, ["Y"] = 2};
         var first = _engine.Compile<int, long>(expression, args);
         args["x"] = 8;
         Assert.Equal(13, first(10));
         Assert.Equal(16, _engine.Evaluate<int, long>(10, expression, args));
         Assert.Equal(8, _engine.Evaluate<int, long>(10, expression,
            new Dictionary<string, object?> {["y"] = 5, ["X"] = 3}));
         Assert.Equal(1, _engine.GetCacheStatistics().Misses);
         args["x"] = 8L;
         Assert.Equal(16, _engine.Evaluate<int, long>(10, expression, args));
         Assert.Equal(2, _engine.GetCacheStatistics().Misses);
         args["X"] = 4;
         Assert.Throws<ArgumentException>(() => _engine.Compile<int, long>(expression, args));
      }

      [Fact]
      public void DifferentParameterValuesNeverLeakBetweenConcurrentCalls()
      {
         var answers = new int[100];
         Parallel.For(0, answers.Length, i =>
            answers[i] = _engine.Evaluate<int, int>(100, "f + @increment", new {increment = i}));

         Assert.Equal(Enumerable.Range(100, answers.Length), answers);
         Assert.Equal(1, _engine.GetCacheStatistics().Misses);
         Assert.Equal(99, _engine.GetCacheStatistics().Hits);
      }

      [Fact]
      public void AParameterWithTheWrongTypeCannotReuseAnEarlierCompilation()
      {
         var engine = new RuleEngine.Kernel(expressionCacheCapacity: 1);
         const string rule = "f >= @threshold";
         Assert.True(engine.Validate(3, rule, new {threshold = 1}));
         var invalid = engine.ValidateDetailed(3, rule, new {threshold = true});
         Assert.Equal(RuleErrorStage.Compilation, Assert.Single(invalid.Results).Error?.Stage);
         Assert.False(engine.Validate(3, rule, new {threshold = 4}));
         var stats = engine.GetCacheStatistics();
         Assert.Equal(1, stats.CompilationFailures);
         Assert.Equal(0, stats.Evictions);
         Assert.Equal(1, stats.Hits);
      }

      [Fact]
      public void OptionalParametersDoNotChangeKeySelectionOrShortCircuiting()
      {
         var engine = new RuleEngine.Kernel(caseSensitiveRuleKeys: true);
         engine.AddRules(new[]
         {
            new Rule {Key = "A", Expression = "f > @Limit"},
            new Rule {Key = "A", Expression = "f > @Missing"}
         });
         var parameters = new {limit = 1};
         Assert.False(engine.ValidateAny(2, "a", parameters));
         Assert.True(engine.ValidateAny(2, "A", parameters));
         Assert.False(engine.ValidateAll(1, "A", parameters));
         Assert.Equal(ValidationStatus.Error, engine.ValidateAnyDetailed(2, "A", parameters).Status);
         Assert.Equal(ValidationStatus.NoMatchingRules, engine.CheckRules<int>("a", parameters).Status);
      }

      [Fact]
      public void PreflightDoesNotReadGettersAndFailuresKeepTheirStage()
      {
         var parameters = new ThrowingParameters();
         _engine.AddRule(new Rule {Expression = "f > @Limit"});
         Assert.True(_engine.CheckRules<int>(null, parameters).IsValid);
         var result = Assert.Single(_engine.ValidateAllDetailed(1, null, parameters).Results);
         Assert.Equal(RuleErrorStage.Evaluation, result.Error?.Stage);
         Assert.Throws<InvalidOperationException>(() => _engine.ValidateAny(1, null, parameters));
         Assert.Throws<ParseException>(() => _engine.Validate(1, "@Limit.GetType() != null", parameters));
         Assert.Throws<ParseException>(() => _engine.Validate(1, "new (@Limit as Value) != null", parameters));
      }

      private sealed class ThrowingParameters
      {
         public int Limit => throw new InvalidOperationException();
      }
   }
}
