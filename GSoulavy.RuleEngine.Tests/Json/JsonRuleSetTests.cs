using System;
using System.Linq;
using System.Text.Json;
using GSoulavy.RuleEngine.Json;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Json
{
   public class JsonRuleSetTests
   {
      [Fact]
      public void MinimalDocumentUsesRuleDefaultsAndCanBePreviewedWithoutPublishing()
      {
         var engine = new RuleEngine.Kernel();
         var document = JsonRuleSet.Parse("""{"schemaVersion":1,"rules":[{"expression":"f > 0"}]}""");

         var rule = Assert.Single(document.Rules);
         Assert.Equal(1, document.SchemaVersion);
         Assert.True(rule.IsEnabled);
         Assert.Equal(RuleSeverity.Error, rule.Severity);
         Assert.Null(rule.Key);
         Assert.Null(rule.Code);
         Assert.True(engine.CheckProposedRules<int>(document.Rules).IsValid);
         Assert.Empty(engine.GetRules());
      }

      [Fact]
      public void RoundTripPreservesDocumentAndLiteralText()
      {
         var document = new JsonRuleSet
         {
            Schema = "./rules.schema.json", Name = "Éligibilité", Version = "2026.12",
            Rules =
            {
               new JsonRule
               {
                  Key = "Ids", Code = "MATCH", Name = "Check value", FailureMessage = "First\n\"second\"",
                  Expression = "  f == \"Café @item\"  ", Severity = RuleSeverity.Information, IsEnabled = false
               }
            }
         };
         var json = document.ToJson();
         Assert.Contains("\"severity\": \"Information\"", json);
         var copy = JsonRuleSet.Parse(json);
         Assert.Equal(json, copy.ToJson());
         Assert.Equal(document.Schema, copy.Schema);
         Assert.Equal(document.Name, copy.Name);
         Assert.Equal(document.Version, copy.Version);
         var rule = Assert.Single(copy.Rules);
         Assert.Equal(document.Rules[0].Expression, rule.Expression);
         Assert.Equal(document.Rules[0].FailureMessage, rule.FailureMessage);
         Assert.False(rule.IsEnabled);
      }

      [Fact]
      public void ExportCopiesOneSnapshotWithOrderDuplicatesAndEnabledStatesButNoRuntimeData()
      {
         var engine = new RuleEngine.Kernel();
         var rule = new Rule
         {
            Key = "Sales", Expression = "f >= @Minimum", Code = "LIMIT", Name = "Spend",
            FailureMessage = "Below minimum", Severity = RuleSeverity.Warning
         };
         var first = engine.RegisterRule(rule);
         var second = engine.RegisterRule(rule);
         engine.SetRuleEnabled(first, false);
         engine.ValidateAll(1, "sales", new {Minimum = 345678});
         var document = JsonRuleSet.FromEngine(engine, "Offers", "v3");
         engine.ClearRules();
         var json = document.ToJson();
         Assert.DoesNotContain(first.ToString(), json);
         Assert.DoesNotContain("345678", json);
         Assert.DoesNotContain("parameters", json);

         var reload = engine.ReloadJson<int>(json, new {Minimum = 10});
         Assert.True(reload.Succeeded);
         Assert.Equal("Offers", reload.Name);
         Assert.Equal("v3", reload.Version);
         var restored = engine.GetRules();
         Assert.Equal(new[] {false, true}, restored.Select(x => x.IsEnabled));
         Assert.All(restored, registration =>
         {
            Assert.NotEqual(first, registration.Id);
            Assert.NotEqual(second, registration.Id);
            Assert.Equal(rule.Expression, registration.Expression);
            Assert.Equal(rule.Key, registration.Key);
            Assert.Equal(rule.Code, registration.Code);
            Assert.Equal(rule.Name, registration.Name);
            Assert.Equal(rule.FailureMessage, registration.FailureMessage);
            Assert.Equal(rule.Severity, registration.Severity);
         });
         Assert.NotEqual(restored[0].Id, restored[1].Id);
         var result = engine.ValidateAllDetailed(1, "SALES", new {minimum = 5});
         Assert.True(result.IsValid);
         Assert.Equal(restored[1].Id, Assert.Single(result.Failures).RuleId);
      }

      [Fact]
      public void InvalidInMemoryDocumentsCannotBeSerialized()
      {
         var document = JsonRuleSet.FromEngine(new RuleEngine.Kernel());
         Assert.Throws<JsonException>(() => document.ToJson());
         document.Rules.Add(new JsonRule {Expression = " "});
         Assert.Throws<JsonException>(() => document.ToJson());
         document.Rules[0].Expression = "true";
         document.Rules[0].Severity = (RuleSeverity)77;
         Assert.Throws<JsonException>(() => document.ToJson());
         document.Rules[0].Severity = RuleSeverity.Error;
         document.SchemaVersion = 2;
         Assert.Throws<JsonException>(() => document.ToJson());
      }

      [Fact]
      public void DisabledStateIsCopiedOnRegistrationAndUpdateStillRetainsTheCurrentState()
      {
         var engine = new RuleEngine.Kernel();
         var rule = new JsonRule {Expression = "true", IsEnabled = false};
         var id = engine.RegisterRule(rule);
         rule.IsEnabled = true;
         Assert.False(engine.ValidateAll(1));
         Assert.True(engine.UpdateRule(id, rule));
         Assert.False(Assert.Single(engine.GetRules()).IsEnabled);
         Assert.True(engine.SetRuleEnabled(id, true));
         Assert.True(engine.ValidateAll(1));
         engine.ReplaceRules(new[] {new JsonRule {Expression = "true", IsEnabled = false}});
         Assert.Equal(ValidationStatus.NoMatchingRules, engine.ValidateAllDetailed(1).Status);
      }
   }
}
