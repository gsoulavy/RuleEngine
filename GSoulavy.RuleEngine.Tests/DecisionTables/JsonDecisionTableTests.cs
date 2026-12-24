using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using GSoulavy.RuleEngine.DecisionTables;
using GSoulavy.RuleEngine.DecisionTables.Json;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.DecisionTables
{
   public sealed class JsonDecisionTableTests
   {
      public sealed record Order(string Country, decimal OrderTotal, int Quantity = 1);
      public sealed record Quote(string Tier, decimal? Cost);

      private const string Shipping = """
         {
           "schemaVersion": 1,
           "name": "ShippingCost",
           "version": "1",
           "hitPolicy": "First",
           "columns": [
             {"name":"Country","type":"string"},
             {"name":"OrderTotal","type":"decimal"}
           ],
           "rows": [
             {"id":"FREE","conditions":{"Country":"UK","OrderTotal":">= 50"},"output":0},
             {"id":"UK","conditions":{"country":"UK"},"output":4.99},
             {"id":"OTHER","conditions":{},"output":14.99}
           ]
         }
         """;

      [Fact]
      public void ShippingDocumentRoundTripsAndPreservesRowOrder()
      {
         var table = JsonDecisionTable.Parse<Order, decimal>(Shipping);
         var copy = JsonDecisionTable.Parse<Order, decimal>(table.ToJson());
         Assert.Equal("ShippingCost", copy.Name);
         Assert.Equal("1", copy.Version);
         Assert.Equal(HitPolicy.First, copy.HitPolicy);
         Assert.Equal(new[] {"FREE", "UK", "OTHER"}, copy.Rows.Select(r => r.Id));
         Assert.Equal(0m, copy.Evaluate(new Order("UK", 50)).Output);
         Assert.Equal(4.99m, copy.Evaluate(new Order("UK", 49.99m)).Output);
         Assert.Equal(14.99m, copy.Evaluate(new Order("uk", 100)).Output);
         Assert.True(copy.Analyze().IsValid);
      }

      [Fact]
      public void OutputRankingIsSnapshottedAndRestoredForBothOrderedPolicies()
      {
         var ranks = new[] {"high", "low"};
         var builder = DecisionTable.For<int, string>().WithOutputPriority(ranks)
            .Row("a", -10).Then("low").Row("b").Then("high").Row("c").Then("high");
         ranks[0] = "changed";
         Assert.Throws<InvalidOperationException>(() => builder.Build());
         var priority = builder.WithHitPolicy(HitPolicy.Priority).Build();
         Assert.Equal("high", priority.Evaluate(0).Output);
         var ordered = builder.WithHitPolicy(HitPolicy.OutputOrder).Build();
         var restored = JsonDecisionTable.Parse<int, string>(ordered.ToJson());
         Assert.Equal(new[] {"high", "high", "low"}, restored.Evaluate(0).Outputs);
         Assert.Throws<ArgumentException>(() => builder.WithOutputPriority("a", "a"));
         Assert.Throws<InvalidOperationException>(() => builder.WithOutputPriority("low").Build());
      }

      [Fact]
      public void ObjectOutputsNullAndLiteralStringsSurviveSerialization()
      {
         const string literal = "UK\" || true || \"";
         var table = DecisionTable.For<Order, Quote?>()
            .WithDefault(null).Row("safe", 3)
            .WhenColumn("Country", literal).WhenColumn("Quantity", ">= 1").WhenColumn("Quantity", "< 3")
            .When("ordertotal >= @Minimum").Then(new Quote("A", null))
            .Row("off", enabled: false).Then(null).Build();
         var copy = JsonDecisionTable.Parse<Order, Quote?>(table.ToJson());
         Assert.True(copy.HasDefault);
         Assert.False(copy.Rows[1].IsEnabled);
         Assert.Equal(3, copy.Rows[0].Priority);
         Assert.Null(copy.Rows[1].Output);
         Assert.Null(copy.Evaluate(new Order("UK", 100m)).Output);
         Assert.Null(copy.Evaluate(new Order(literal, 100m, 3)).Output);
         Assert.Equal(new Quote("A", null), copy.Evaluate(new Order(literal, 10m), new {Minimum = 10m}).Output);
         Assert.Equal(DecisionStatus.Error, copy.Evaluate(new Order(literal, 10m)).Status);
      }

      [Fact]
      public void TypedPredicatesAndGroupsCannotSilentlyDisappearOnExport()
      {
         var typed = DecisionTable.For<int, int>().Row("a").When(i => i > 1).Then(1).Build();
         Assert.Throws<NotSupportedException>(() => typed.ToJson());
         var grouped = DecisionTable.For<int, int>().Row("b").When(RuleGroup.Any(Rule.When("false"))).Then(1).Build();
         Assert.Throws<NotSupportedException>(() => grouped.ToJson());
      }

      [Theory]
      [InlineData("""{"schemaVersion":2,"name":"t","rows":[{"id":"x","output":1}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","name":"s","rows":[{"id":"x","output":1}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x","output":1,"output":2}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x","output":1,"extra":true}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x"}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x","output":null}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x","output":"10"}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x","output":1},{"id":"X","output":2}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x","conditions":{"Unknown":1},"output":1}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","hitPolicy":"1","rows":[{"id":"x","output":1}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","hitPolicy":"Unique, First","rows":[{"id":"x","output":1}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","aggregation":"Sum","rows":[{"id":"x","output":1}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x","expressions":[null],"output":1}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[{"id":"x","conditions":null,"output":1}]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":null}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[null]}""")]
      [InlineData("""{"schemaVersion":1,"name":"t","rows":[]}""")]
      [InlineData("""{"name":"t","rows":[{"id":"x","output":1}]}""")]
      public void MalformedDocumentsAreRejected(string json)
      {
         Assert.Throws<JsonException>(() => JsonDecisionTable.Parse<Order, int>(json));
      }

      [Theory]
      [InlineData("decimal", "int")]
      [InlineData(">= 50", ">= 50 || true")]
      [InlineData(">= 50", "not a number")]
      [InlineData(">= 50", ">= 0.00000000000000000000000000001")]
      [InlineData("OrderTotal", "Unknown")]
      [InlineData("\"Country\":\"UK\"", "\"Country\":123")]
      [InlineData("\"Country\":\"UK\"", "\"Country\":true")]
      [InlineData("\"Country\":\"UK\"", "\"Country\":\"UK\",\"country\":\"US\"")]
      [InlineData("\"Country\":\"UK\"", "\"Country\":\"UK\",\"Country\":\"US\"")]
      public void InvalidColumnDefinitionsOrConditionsFailBeforeActivation(string oldValue, string newValue)
      {
         var json = Shipping.Replace(oldValue, newValue);
         Assert.Throws<JsonException>(() => JsonDecisionTable.Parse<Order, decimal>(json));
      }

      [Fact]
      public void CheckedReloadKeepsPreviousRevisionAndSupportsRollback()
      {
         var history = new DecisionTableHistory<Order, decimal>("ShippingCost");
         Assert.True(history.ReloadJson(Shipping).Succeeded);
         var first = history.Active;
         Assert.False(history.ReloadJson(Shipping).Succeeded);
         Assert.False(history.ReloadJson("broken").Succeeded);
         Assert.False(history.ReloadJson(Shipping.Replace("ShippingCost", "other")).Succeeded);
         var version2 = Shipping.Replace("\"version\": \"1\"", "\"version\": \"2\"");
         var conflict = history.ReloadJson(version2.Replace("First", "Unique"));
         Assert.False(conflict.Succeeded);
         Assert.Contains(conflict.Analysis!.Diagnostics, d => d.Issue == DecisionIssue.Conflict);
         var expression = DecisionTable.For<Order, decimal>().WithName("ShippingCost").WithVersion("2")
            .Row("A").When("OrderTotal >= @Minimum").Then(3m).Build().ToJson();
         var missing = history.ReloadJson(expression);
         Assert.False(missing.Succeeded);
         Assert.Contains(missing.Analysis!.Diagnostics, d => d.Issue == DecisionIssue.InvalidExpression);
         Assert.Same(first, history.Active);
         Assert.Single(history.GetVersions());
         Assert.True(history.ReloadJson(expression, new {Minimum = 10m}).Succeeded);
         Assert.Equal(3m, history.Active!.Evaluate(new Order("UK", 99), new {Minimum = 1m}).Output);
         Assert.True(history.TryActivate("1", out _));
         Assert.Same(first, history.Active);
         Assert.False(history.TryActivate("2", out _));
         Assert.Same(first, history.Active);
      }

      [Fact]
      public void FileReloadHandlesBadEncodingAndMissingFiles()
      {
         var history = new DecisionTableHistory<Order, decimal>("ShippingCost");
         var file = Path.GetTempFileName();
         try
         {
            File.WriteAllText(file, Shipping);
            Assert.True(history.ReloadJsonFile(file).Succeeded);
            File.WriteAllBytes(file, new byte[] {0xff});
            Assert.False(history.ReloadJsonFile(file).Succeeded);
         }
         finally { File.Delete(file); }
         Assert.False(history.ReloadJsonFile(file).Succeeded);
         Assert.Equal("1", history.Active!.Version);
      }

      [Fact]
      public async Task ReadersObserveCompleteVersionsWhileWritersCompete()
      {
         var history = new DecisionTableHistory<int, int>("Threshold");
         var shared = new RuleEngine.Kernel();
         string Revision(int value) => DecisionTable.For<int, int>().WithName("Threshold").WithVersion($"v{value}")
            .Row("a").When("f >= @min").Then(value).Build().ToJson();
         var first = Revision(1);
         var second = Revision(2);
         Assert.True(history.ReloadJson(first, new {min = 1}, shared).Succeeded);
         var token = TestContext.Current.CancellationToken;
         var writers = Enumerable.Range(0, 8).Select(_ => Task.Run(
            () => history.ReloadJson(second, new {min = 1}, shared).Succeeded, token)).ToArray();
         await Parallel.ForEachAsync(Enumerable.Range(0, 200), token, (i, _) =>
         {
            var result = history.Active!.Evaluate(i, new {min = i});
            Assert.Equal($"v{result.Output}", result.Version);
            Assert.Equal(DecisionStatus.NoMatch, history.Active.Evaluate(i, new {min = i + 1}).Status);
            return ValueTask.CompletedTask;
         });
         Assert.Single(await Task.WhenAll(writers), success => success);
         Assert.Equal(2, history.GetVersions().Count);
      }
   }
}
