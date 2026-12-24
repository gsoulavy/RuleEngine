using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using GSoulavy.RuleEngine.Json;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Json
{
   public class JsonReloadTests
   {
      private readonly IParameterizedRuleEngine _engine = new RuleEngine.Kernel();

      [Theory]
      [InlineData("")]
      [InlineData("{")]
      [InlineData("null")]
      [InlineData("[]")]
      [InlineData("""{"rules":[{"expression":"true"}]}""")]
      [InlineData("""{"schemaVersion":2,"rules":[{"expression":"true"}]}""")]
      [InlineData("""{"schemaVersion":"1","rules":[{"expression":"true"}]}""")]
      [InlineData("""{"schemaVersion":1,"schemaVersion":1,"rules":[{"expression":"true"}]}""")]
      [InlineData("""{"schemaVersion":1,"version":1,"rules":[{"expression":"true"}]}""")]
      [InlineData("""{"schemaVersion":1,"Rules":[{"expression":"true"}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true"}],"parameters":{}}""")]
      [InlineData("""{"schemaVersion":1}""")]
      [InlineData("""{"schemaVersion":1,"rules":null}""")]
      [InlineData("""{"schemaVersion":1,"rules":[]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true"},null]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":null}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":" \t "}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":true}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true","expression":"false"}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true","enabled":false}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true","isEnabled":"false"}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true","severity":1}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true","severity":"warning"}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true","severity":"Warning, Error"}]}""")]
      [InlineData("""{"schemaVersion":1,"rules":[{"expression":"true","severity":"Unknown"}]}""")]
      public void InvalidDocumentsFailBeforeCompilationAndKeepTheCurrentSet(string json)
      {
         var original = _engine.RegisterRule(new Rule {Expression = "f > 0"});

         Assert.Throws<JsonException>(() => JsonRuleSet.Parse(json));
         var reload = _engine.ReloadJson<int>(json);
         Assert.False(reload.Succeeded);
         Assert.IsType<JsonException>(reload.Error);
         Assert.Null(reload.Report);
         Assert.Equal(original, Assert.Single(_engine.GetRules()).Id);
         Assert.True(_engine.ValidateAll(2));
      }

      [Fact]
      public void AllCompilationErrorsAreReportedEvenForDisabledAndAdvisoryRules()
      {
         var original = _engine.RegisterRule(new Rule {Expression = "f >= 0"});
         var reload = _engine.ReloadJson<int>("""
            {
              "schemaVersion": 1, "name": "Proposal", "version": "2",
              "rules": [
                { "code": "GOOD", "expression": "true" },
                { "code": "SYNTAX", "expression": "f >", "isEnabled": false },
                { "code": "TYPE", "expression": "f + 1", "severity": "Information" },
                { "code": "PARAM", "expression": "f >= @Minimum" }
              ]
            }
            """);

         Assert.False(reload.Succeeded);
         Assert.Null(reload.Error);
         Assert.Equal("Proposal", reload.Name);
         Assert.Equal("2", reload.Version);
         Assert.NotNull(reload.Report);
         Assert.Equal(ValidationMode.Check, reload.Report.Mode);
         Assert.Equal(3, reload.Report.ErrorCount);
         Assert.Equal(new[] {"GOOD", "SYNTAX", "TYPE", "PARAM"}, reload.Report.Results.Select(r => r.Code));
         Assert.All(reload.Report.Results.Skip(1), r => Assert.Equal(RuleErrorStage.Compilation, r.Error?.Stage));
         Assert.Equal(original, Assert.Single(_engine.GetRules()).Id);
         Assert.False(_engine.ValidateAll(-1));
      }

      [Fact]
      public void CheckedReloadUsesParametersButDoesNotEvaluatePredicatesOrPersistValues()
      {
         const string json = """
            {
              "schemaVersion": 1,
              "rules": [
                { "key": "Eligibility", "expression": "age >= @Minimum", "failureMessage": "Too young" },
                { "key": "Eligibility", "expression": "f.Age >= 21", "severity": "Warning" },
                { "key": "Other", "expression": "10 / Age > 1" },
                { "key": "Other", "expression": "false", "isEnabled": false }
              ]
            }
            """;
         var old = _engine.RegisterRule(new Rule {Expression = "false"});
         var reload = _engine.ReloadJson<Applicant>(json, new {Minimum = 30});

         Assert.True(reload.Succeeded);
         Assert.Null(reload.Error);
         Assert.NotNull(reload.Report);
         Assert.Equal(4, reload.Report.PassedCount);
         Assert.Equal(_engine.GetRules().Select(r => (Guid?)r.Id), reload.Report.Results.Select(r => r.RuleId));
         Assert.DoesNotContain(_engine.GetRules(), r => r.Id == old);
         Assert.False(_engine.GetRules().Last().IsEnabled);
         var report = _engine.ValidateAllDetailed(new Applicant(18), "eligibility", new {Minimum = 18});
         Assert.True(report.IsValid);
         Assert.Equal(RuleSeverity.Warning, Assert.Single(report.Failures).Severity);
         Assert.False(_engine.ValidateAll(new Applicant(18), "Eligibility", new {Minimum = 19}));
         var runtime = _engine.ValidateAllDetailed(new Applicant(0), "Other");
         Assert.Equal(RuleErrorStage.Evaluation, Assert.Single(runtime.Results).Error?.Stage);
      }

      [Fact]
      public async Task ConcurrentReloadsOnlyExposeCompleteSetsWithTheirInitialStates()
      {
         const string first = """{"schemaVersion":1,"rules":[{"expression":"true","code":"A"}]}""";
         const string second = """
            {"schemaVersion":1,"rules":[
              {"expression":"false","isEnabled":false,"code":"B"},
              {"expression":"true","code":"C"}]}
            """;
         Assert.True(_engine.ReloadJson<int>(first).Succeeded);
         var writer = Task.Run(() =>
         {
            for (var i = 0; i < 100; i++)
            {
               Assert.True(_engine.ReloadJson<int>(second).Succeeded);
               Assert.False(_engine.ReloadJson<int>("{}").Succeeded);
               Assert.True(_engine.ReloadJson<int>(first).Succeeded);
            }
         }, TestContext.Current.CancellationToken);

         for (var i = 0; i < 300; i++)
         {
            var result = _engine.ValidateAllDetailed(i);
            Assert.True(result.IsValid);
            Assert.True(Assert.Single(result.Results).Code is "A" or "C");
            var rules = _engine.GetRules();
            Assert.True(rules is [{Code: "A", IsEnabled: true}] or
               [{Code: "B", IsEnabled: false}, {Code: "C", IsEnabled: true}]);
         }
         await writer;
      }

      public sealed record Applicant(int Age);
   }
}
