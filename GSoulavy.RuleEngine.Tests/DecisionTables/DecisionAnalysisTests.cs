using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GSoulavy.RuleEngine.DecisionTables;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.DecisionTables
{
   public sealed class DecisionAnalysisTests
   {
      public sealed record Fact(int Age, decimal Price = 0m, string? Name = null, bool? Active = null);

      [Fact]
      public void IntegerPartitionsDistinguishGapsOverlapsAndAdjacentBounds()
      {
         var builder = DecisionTable.For<Fact, string>().Row("minor").WhenColumn("age", "< 18").Then("under");
         var first = builder.Build();
         Assert.Contains(first.Analyze().Diagnostics, d => d.Issue == DecisionIssue.MissingCoverage);
         var covered = builder.Row("adult").WhenColumn("Age", ">= 18").Then("over").Build();
         Assert.Empty(covered.Analyze().Diagnostics);
         Assert.Equal("over", covered.Evaluate(new Fact(18)).Output);
         Assert.Equal("under", covered.Evaluate(new Fact(17)).Output);
         var conflict = builder.Row("overlap").WhenColumn("AGE", "18").Then("over").Build().Analyze();
         Assert.False(conflict.IsValid);
         Assert.Contains(conflict.Diagnostics, d => d.Issue == DecisionIssue.Conflict &&
            d.RowIds.SequenceEqual(new[] {"adult", "overlap"}));
         Assert.True(first.Analyze().IsComplete);
      }

      [Fact]
      public void DecimalPartitionsUseRepresentableNeighborsIncludingExtremes()
      {
         var builder = DecisionTable.For<Fact, int>().WithHitPolicy(HitPolicy.First)
            .Row("negative").WhenColumn("Price", "< 0").Then(-1)
            .Row("zero").WhenColumn("Price", "0").Then(0)
            .Row("positive").WhenColumn("Price", ">= 0.0000000000000000000000000001").Then(1);
         var table = builder.Build();
         Assert.Empty(table.Analyze().Diagnostics);
         Assert.Equal(1, table.Evaluate(new Fact(1, 0.0000000000000000000000000001m)).Output);
         Assert.Equal(-1, table.Evaluate(new Fact(1, decimal.MinValue)).Output);
         var impossible = builder.Row("below").WhenColumn("Price", "< -79228162514264337593543950335").Then(-2)
            .Row("above").WhenColumn("Price", ">79228162514264337593543950335").Then(2).Build();
         Assert.Equal(2, impossible.Analyze().Diagnostics.Count(d => d.Issue == DecisionIssue.Contradiction));
      }

      [Fact]
      public void NullEmptyAndCaseSensitiveTextBehaveAsDifferentValues()
      {
         var table = DecisionTable.For<Fact, int>()
            .Row("n").WhenColumn("Name", null).WhenColumn("Active", null).Then(1)
            .Row("e").WhenColumn("Name", "").Then(2)
            .Row("a").WhenColumn("Name", "Alice").WhenColumn("Active", "true").Then(3)
            .WithDefault(4).Build();
         Assert.Empty(table.Analyze().Diagnostics);
         Assert.Equal(1, table.Evaluate(new Fact(0)).Output);
         Assert.Equal(2, table.Evaluate(new Fact(0, Name: "")).Output);
         Assert.Equal(3, table.Evaluate(new Fact(0, Name: "Alice", Active: true)).Output);
         Assert.Equal(4, table.Evaluate(new Fact(0, Name: "alice", Active: true)).Output);
         Assert.Equal(4, table.Evaluate(new Fact(0, Active: false)).Output);
      }

      [Fact]
      public void FirstReportsDuplicatesShadowingAndContradictionsButIgnoresDisabledCells()
      {
         var table = DecisionTable.For<Fact, int>().WithHitPolicy(HitPolicy.First)
            .Row("a").WhenColumn("Age", "> 3").Then(1)
            .Row("copy").WhenColumn("Age", "> 3").Then(2)
            .Row("b").WhenColumn("Age", ">= 8").Then(3)
            .Row("c").WhenColumn("Age", "< 2").WhenColumn("Age", "> 1").Then(4)
            .Row("disabled", enabled: false).Then(0).Build();
         var report = table.Analyze();
         Assert.False(report.IsValid);
         Assert.Contains(report.Diagnostics, d => d.Issue == DecisionIssue.Duplicate);
         Assert.Contains(report.Diagnostics, d => d.Issue == DecisionIssue.Overlap);
         Assert.Contains(report.Diagnostics, d => d.Issue == DecisionIssue.Unreachable && d.RowIds.Contains("b"));
         Assert.Contains(report.Diagnostics, d => d.Issue == DecisionIssue.MissingCoverage);
         Assert.Contains(report.Diagnostics, d => d.Issue == DecisionIssue.Contradiction && d.RowIds.Contains("c"));
         Assert.DoesNotContain(report.Diagnostics, d => d.Issue == DecisionIssue.Conflict);
      }

      [Fact]
      public void AnalysisChecksDisabledExpressionsAndNeverInvokesPredicates()
      {
         var calls = 0;
         var table = DecisionTable.For<Fact, int>()
            .Row("predicate").When(_ => {calls++; return true;}).Then(1)
            .Row("parameter", enabled: false).When("Age >= @Min").Then(2).Build();
         var report = table.Analyze();
         Assert.False(report.IsValid);
         Assert.Contains(report.Diagnostics, d => d.Issue == DecisionIssue.InvalidExpression &&
            d.RowIds.Contains("parameter"));
         var valid = table.Analyze(new {Min = 5});
         Assert.True(valid.IsValid);
         Assert.False(valid.IsComplete);
         Assert.Contains(valid.Diagnostics, d => d.Issue == DecisionIssue.UnverifiedCondition);
         Assert.Equal(0, calls);
      }

      [Fact]
      public void LargeCrossProductsAreReportedAsIncomplete()
      {
         var builder = DecisionTable.For<Fact, int>();
         for (var i = 0; i < 100; i++)
         {
            var number = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            builder.Row(number).WhenColumn("Age", number).WhenColumn("Name", number).Then(i);
         }
         var table = builder.Build();
         var report = table.Analyze();
         Assert.False(report.IsComplete);
         Assert.True(report.IsValid);
         Assert.Equal(DecisionIssue.AnalysisLimit, Assert.Single(report.Diagnostics).Issue);
         Assert.Equal(85, table.Evaluate(new Fact(85, Name: "85")).Output);
      }

      [Fact]
      public void ComparisonEnumeratesOnceAndCountsStatusAndOutputChanges()
      {
         var current = DecisionTable.For<Fact, string>().WithVersion("1")
            .Row("a").When("age >= @Min").Then("adult").Build();
         var proposed = DecisionTable.For<Fact, string>().WithVersion("2")
            .Row("b").When("age >= @Min").Then("eligible").Build();
         var calls = 0;
         IEnumerable<Fact> Inputs()
         {
            calls++;
            yield return new Fact(15);
            yield return new Fact(18);
            yield return new Fact(21);
         }
         var token = TestContext.Current.CancellationToken;
         var result = current.Compare(proposed, Inputs(), new {Min = 18}, new {Min = 21}, token);
         Assert.Equal(1, calls);
         Assert.Equal(new[] {1, 2}, result.ChangedIndices);
         Assert.Equal(2, result.Current.RowHits["A"]);
         Assert.Equal(1, result.Proposed.MatchedCount);
         Assert.Equal(2, result.Proposed.NoMatchCount);
         Assert.Equal(3, current.Simulate(Inputs(), cancellationToken: token).ErrorCount);
         using var cts = new CancellationTokenSource();
         cts.Cancel();
         Assert.Throws<OperationCanceledException>(() => current.Simulate(Inputs(), cancellationToken: cts.Token));
         Assert.Throws<OperationCanceledException>(() => current.Compare(proposed, Inputs(), cancellationToken: cts.Token));
         Assert.Equal(2, calls);
      }
   }
}
