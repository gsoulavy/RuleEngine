using System;
using System.Linq;
using System.Threading;
using GSoulavy.RuleEngine.DecisionTables;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.DecisionTables
{
   public sealed class DecisionTableTests
   {
      public sealed record Order(string Country, decimal Total, int Items = 1);
      private static readonly Order Uk = new("UK", 50m);

      [Theory]
      [InlineData(HitPolicy.Unique, DecisionStatus.Conflict, "")]
      [InlineData(HitPolicy.Any, DecisionStatus.Conflict, "")]
      [InlineData(HitPolicy.First, DecisionStatus.Matched, "B")]
      [InlineData(HitPolicy.Priority, DecisionStatus.Matched, "A")]
      [InlineData(HitPolicy.Collect, DecisionStatus.Matched, "BAC")]
      [InlineData(HitPolicy.RuleOrder, DecisionStatus.Matched, "BAC")]
      [InlineData(HitPolicy.OutputOrder, DecisionStatus.Matched, "ACB")]
      public void PoliciesUseStableOrderAndKeepAllVisitedMatches(HitPolicy policy, DecisionStatus status, string outputs)
      {
         var table = DecisionTable.For<Order, string>().WithName("shipping").WithVersion("1")
            .WithHitPolicy(policy).WithDefault("unused")
            .Row("disabled", -10, false).When(_ => throw new Exception()).Then("D")
            .Row("second", 2).WhenColumn("Total", ">= 50").Then("B")
            .Row("first", 1).When(x => x.Items > 0).Then("A")
            .Row("tied", 1).Then("C").Build();

         var result = table.EvaluateDetailed(Uk);
         Assert.Equal(status, result.Status);
         Assert.Equal(outputs, string.Concat(result.Outputs));
         Assert.Equal("1", result.Version);
         Assert.Equal("shipping", result.Name);
         Assert.Equal(policy, result.HitPolicy);
         Assert.Equal(policy == HitPolicy.First ? new[] {"second"} : new[] {"second", "first", "tied"},
            result.MatchedRows);
         Assert.Equal(result.MatchedRows, result.EvaluatedRows.Select(r => r.Id));
         Assert.Equal(result.Outputs, table.Evaluate(Uk).Outputs);
         if (outputs.Length != 1)
            Assert.Throws<InvalidOperationException>(() => result.Output);
         else
            Assert.Equal(outputs, result.Output);
      }

      [Fact]
      public void ColumnValuesAreReadOncePerEvaluationAndNeverByAnalysis()
      {
         var input = new Counter();
         var table = DecisionTable.For<Counter, int>()
            .Row("odd").WhenColumn("Value", "1").Then(1)
            .Row("even").WhenColumn("value", "2").Then(2).Build();
         Assert.True(table.Analyze().IsValid);
         Assert.Equal(1, table.Evaluate(input).Output);
         Assert.Equal(2, table.EvaluateDetailed(input).Output);
      }

      private sealed class Counter
      {
         private int _value;
         public int Value => ++_value;
      }

      [Fact]
      public void AnyAllowsEqualRecordsWhileUniqueRejectsEvenEqualOutputs()
      {
         var builder = DecisionTable.For<int, Order>().Row("a").Then(Uk).Row("b").Then(new Order("UK", 50m));
         Assert.Equal(DecisionStatus.Conflict, builder.Build().Evaluate(0).Status);
         var any = builder.WithHitPolicy(HitPolicy.Any).Build();
         Assert.Equal(Uk, any.Evaluate(0).Output);
         Assert.True(any.Analyze().IsValid);
      }

      [Fact]
      public void NoMatchAndFallbackAreDistinctFromZeroAndNull()
      {
         var builder = DecisionTable.For<int, int>().Row("zero").When(i => i == 0).Then(0);
         var original = builder.Build();
         var updated = builder.WithDefault(0).Build();
         Assert.False(original.HasDefault);
         Assert.Equal(0, original.Evaluate(0).Output);
         Assert.Equal(DecisionStatus.NoMatch, original.Evaluate(1).Status);
         Assert.False(original.Evaluate(1).HasOutput);
         Assert.Equal(DecisionStatus.Defaulted, updated.Evaluate(1).Status);
         Assert.Equal(0, updated.Evaluate(1).Output);
         Assert.Empty(updated.Evaluate(1).MatchedRows);
         var nullable = DecisionTable.For<int, string?>().Row("null").Then(null).Build().Evaluate(1);
         Assert.True(nullable.HasOutput);
         Assert.Null(nullable.Output);
      }

      [Fact]
      public void PredicatesGroupsAndNamedParametersReuseTheKernelWithoutChangingRegistrations()
      {
         var engine = new RuleEngine.Kernel();
         engine.AddRule(new Rule { Expression = "false" });
         var table = DecisionTable.For<Order, decimal>(engine)
            .Row("uk").When(x => x.Items > 0).When("total >= @Min")
            .When(RuleGroup.Any(Rule.When("f.country == \"UK\""), Rule.When("false"))).Then(0m)
            .WithDefault(4m).Build();
         Assert.Equal(0m, table.Evaluate(Uk, new {Min = 50m}).Output);
         var hits = engine.GetCacheStatistics().Hits;
         Assert.Equal(4m, table.Evaluate(Uk, new {Min = 51m}).Output);
         Assert.True(engine.GetCacheStatistics().Hits > hits);
         Assert.Equal(4m, table.Evaluate(Uk with {Country = "uk"}, new {Min = 50m}).Output);
         Assert.Equal(DecisionStatus.Error, table.Evaluate(Uk).Status);
         Assert.Equal(1, engine.RuleCount);
      }

      [Fact]
      public void ErrorsDoNotSelectFallbackOrLeakPartialOutputsAndFirstStopsImmediately()
      {
         var builder = DecisionTable.For<int, int>().WithDefault(2)
            .Row("yes").Then(1).Row("bad").When(x => 1 / x == 0).Then(0);
         var result = builder.Build().EvaluateDetailed(0);
         Assert.Equal(DecisionStatus.Error, result.Status);
         Assert.Empty(result.Outputs);
         Assert.Contains("bad", result.Diagnostic);
         Assert.Equal(DecisionStatus.Error, result.EvaluatedRows[1].Status);
         Assert.Equal(1, builder.WithHitPolicy(HitPolicy.First).Build().EvaluateDetailed(0).Output);
         var cancelled = DecisionTable.For<int, int>().Row("stop").When(_ =>
            throw new OperationCanceledException()).Then(1).Build();
         Assert.Throws<OperationCanceledException>(() => cancelled.Evaluate(1));
      }

      [Theory]
      [InlineData(Aggregation.Min, 1)]
      [InlineData(Aggregation.Max, 4)]
      [InlineData(Aggregation.Sum, 5)]
      [InlineData(Aggregation.Count, 2)]
      public void CollectAggregatesInTheDeclaredOutputType(Aggregation aggregation, int expected)
      {
         var table = DecisionTable.For<int, decimal>().WithHitPolicy(HitPolicy.Collect).WithAggregation(aggregation)
            .Row("one").When(i => i > 0).Then(1m).Row("two").When(i => i > 0).Then(4m).Build();
         Assert.Equal(expected, table.Evaluate(2).Output);
         Assert.Equal(DecisionStatus.NoMatch, table.Evaluate(0).Status);
      }

      [Fact]
      public void BadBuilderStatesAndOverflowAreRejected()
      {
         var builder = DecisionTable.For<int, int>();
         Assert.Throws<InvalidOperationException>(() => builder.Build());
         Assert.Throws<InvalidOperationException>(() => builder.Then(1));
         Assert.Throws<InvalidOperationException>(() => builder.When("true"));
         Assert.Throws<ArgumentException>(() => builder.Row(" "));
         builder.Row("one");
         Assert.Throws<InvalidOperationException>(() => builder.Build());
         Assert.Throws<InvalidOperationException>(() => builder.Row("new"));
         builder.Then(int.MaxValue);
         Assert.Throws<ArgumentException>(() => builder.Row("ONE"));
         Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithHitPolicy((HitPolicy)999));
         Assert.Throws<InvalidOperationException>(() => builder.WithAggregation(Aggregation.Sum).Build());
         var overflow = builder.WithHitPolicy(HitPolicy.Collect).Row("more").Then(1).Build();
         Assert.Equal(DecisionStatus.Error, overflow.Evaluate(1).Status);
         Assert.Throws<InvalidOperationException>(() => DecisionTable.For<int, string>().WithHitPolicy(HitPolicy.Collect)
            .WithAggregation(Aggregation.Sum).Row("a").Then("b").Build());
      }
   }
}
