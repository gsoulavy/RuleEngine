using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GSoulavy.RuleEngine.Json
{
   /// <summary>A rule definition with an initial enabled state. Registration IDs are never persisted.</summary>
   public sealed class JsonRule : Rule, IRuleState
   {
      public bool IsEnabled { get; set; } = true;
   }

   /// <summary>An editable document. Parsing checks the format, not the expressions.</summary>
   public sealed class JsonRuleSet
   {
      private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
      {
         PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
         AllowDuplicateProperties = false,
         UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
         DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
         WriteIndented = true,
         Converters = {new SeverityConverter()}
      };

      [JsonPropertyName("$schema")]
      public string? Schema { get; set; }

      [JsonRequired]
      public int SchemaVersion { get; set; } = 1;
      public string? Name { get; set; }
      public string? Version { get; set; }

      [JsonRequired]
      public List<JsonRule> Rules { get; set; } = new List<JsonRule>();

      /// <summary>Read a versioned document. Invalid documents throw JsonException.</summary>
      public static JsonRuleSet Parse(string json)
      {
         if (json == null)
            throw new ArgumentNullException(nameof(json));

         var document = JsonSerializer.Deserialize<JsonRuleSet>(json, Options)
            ?? throw new JsonException("Expected a rule set object.");
         document.Validate();
         return document;
      }

      /// <summary>Copy a single snapshot of the engine, including disabled registrations.</summary>
      public static JsonRuleSet FromEngine(IRuleEngine engine, string? name = null, string? version = null)
      {
         if (engine == null)
            throw new ArgumentNullException(nameof(engine));

         return new JsonRuleSet
         {
            Name = name,
            Version = version,
            Rules = engine.GetRules().Select(rule => new JsonRule
            {
               Key = rule.Key,
               Expression = rule.Expression,
               Code = rule.Code,
               Name = rule.Name,
               FailureMessage = rule.FailureMessage,
               Severity = rule.Severity,
               IsEnabled = rule.IsEnabled
            }).ToList()
         };
      }

      /// <summary>Snapshot a named, versioned document for simulation or checked activation.</summary>
      public RuleSetVersion<T> ToVersion<T>(IRuleGroupEngine? engine = null)
      {
         Validate();
         if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Version))
            throw new JsonException("Supply both name and version to create a rule set revision.");
         return new RuleSetVersion<T>(Name!, Version!, new RuleSet<T>(RuleGroup.FromRules(Rules), engine));
      }

      /// <summary>Validate the document structure and serialize it using the versioned JSON format.</summary>
      public string ToJson()
      {
         Validate();
         return JsonSerializer.Serialize(this, Options);
      }

      private void Validate()
      {
         if (SchemaVersion != 1)
            throw new JsonException($"Unsupported schemaVersion {SchemaVersion}. Expected 1.");
         if (Rules == null || Rules.Count == 0)
            throw new JsonException("Expected a nonempty rules array.");

         for (var i = 0; i < Rules.Count; i++)
         {
            if (string.IsNullOrWhiteSpace(Rules[i]?.Expression))
               throw new JsonException($"Expected a nonblank expression at rules[{i}].expression.");
         }
      }

      // The general enum converter also accepts combinations of names. Only one exact name is valid here.
      private sealed class SeverityConverter : JsonConverter<RuleSeverity>
      {
         public override RuleSeverity Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
         {
            if (reader.TokenType == JsonTokenType.String)
            {
               switch (reader.GetString())
               {
                  case "Error": return RuleSeverity.Error;
                  case "Warning": return RuleSeverity.Warning;
                  case "Information": return RuleSeverity.Information;
               }
            }
            throw new JsonException("Expected Error, Warning or Information.");
         }

         public override void Write(Utf8JsonWriter writer, RuleSeverity value, JsonSerializerOptions options)
         {
            if (value != RuleSeverity.Error && value != RuleSeverity.Warning && value != RuleSeverity.Information)
               throw new JsonException("Unknown rule severity.");
            writer.WriteStringValue(value.ToString());
         }
      }
   }
}
