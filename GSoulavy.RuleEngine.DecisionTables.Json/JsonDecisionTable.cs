using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GSoulavy.RuleEngine.DecisionTables.Json
{
   /// <summary>Schema v1. Only the separate expressions array is interpreted as Dynamic LINQ.</summary>
   public static class JsonDecisionTable
   {
      private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
      {
         PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
         AllowDuplicateProperties = false,
         UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
         RespectRequiredConstructorParameters = true,
         RespectNullableAnnotations = true,
         WriteIndented = true
      };

      private sealed class Document
      {
         [JsonPropertyName("$schema")]
         [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
         public string? Schema { get; set; }
         [JsonRequired]
         public int SchemaVersion { get; set; } = 1;
         [JsonRequired]
         public string Name { get; set; } = "";
         [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
         public string? Version { get; set; }
         public string HitPolicy { get; set; } = "Unique";
         public string Aggregation { get; set; } = "None";
         [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
         public JsonElement OutputPriority { get; set; }
         [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
         public JsonElement DefaultOutput { get; set; }
         public List<Column> Columns { get; set; } = new List<Column>();
         [JsonRequired]
         public List<Row> Rows { get; set; } = new List<Row>();
      }

      private sealed class Column
      {
         [JsonRequired]
         public string Name { get; set; } = "";
         [JsonRequired]
         public string Type { get; set; } = "";
      }

      private sealed class Row
      {
         [JsonRequired]
         public string Id { get; set; } = "";
         public int Priority { get; set; }
         public bool IsEnabled { get; set; } = true;
         public Dictionary<string, JsonElement> Conditions { get; set; } = new Dictionary<string, JsonElement>();
         public List<string> Expressions { get; set; } = new List<string>();
         [JsonRequired]
         public JsonElement Output { get; set; }
      }

      /// <summary>Parse structure, literal cells and typed outputs. Use Analyze to check expression bindings.</summary>
      public static DecisionTable<TInput, TOutput> Parse<TInput, TOutput>(string json, IRuleGroupEngine? engine = null)
      {
         if (json == null)
            throw new ArgumentNullException(nameof(json));
         var doc = JsonSerializer.Deserialize<Document>(json, Options) ?? throw new JsonException("Expected a table.");
         if (doc.SchemaVersion != 1)
            throw new JsonException("Expected schemaVersion 1.");
         try
         {
            var builder = DecisionTable.For<TInput, TOutput>(engine).WithName(doc.Name)
               .WithHitPolicy(ParseEnum<HitPolicy>(doc.HitPolicy))
               .WithAggregation(ParseEnum<Aggregation>(doc.Aggregation));
            if (doc.Version != null)
               builder.WithVersion(doc.Version);
            if (doc.OutputPriority.ValueKind != JsonValueKind.Undefined)
               builder.WithOutputPriority(doc.OutputPriority.Deserialize<TOutput[]>(Options)
                  ?? throw new JsonException("Expected an outputPriority array."));
            if (doc.DefaultOutput.ValueKind != JsonValueKind.Undefined)
               builder.WithDefault(ReadOutput<TOutput>(doc.DefaultOutput));

            var columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var column in doc.Columns)
            {
               if (column == null || columns.ContainsKey(column.Name))
                  throw new JsonException("Expected unique, non-null columns.");
               builder.Column(column.Name, column.Type);
               columns.Add(column.Name, column.Type);
            }
            foreach (var row in doc.Rows)
            {
               if (row == null)
                  throw new JsonException("Expected a non-null row.");
               builder.Row(row.Id, row.Priority, row.IsEnabled);
               var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
               foreach (var cell in row.Conditions)
               {
                  if (!columns.TryGetValue(cell.Key, out var type) || !names.Add(cell.Key))
                     throw new JsonException($"Unknown or repeated column '{cell.Key}' in row '{row.Id}'.");
                  if (cell.Value.ValueKind == JsonValueKind.Array)
                  {
                     if (cell.Value.GetArrayLength() == 0)
                        throw new JsonException("Expected at least one comparison.");
                     foreach (var value in cell.Value.EnumerateArray())
                        builder.WhenColumn(cell.Key, ReadCell(value, type));
                  }
                  else
                     builder.WhenColumn(cell.Key, ReadCell(cell.Value, type));
               }
               foreach (var expression in row.Expressions)
                  builder.When(expression);
               builder.Then(ReadOutput<TOutput>(row.Output));
            }
            return builder.Build();
         }
         catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
         {
            throw new JsonException(ex.Message, ex);
         }
      }

      public static string ToJson<TInput, TOutput>(this DecisionTable<TInput, TOutput> table)
      {
         if (table == null)
            throw new ArgumentNullException(nameof(table));
         if (table.Rows.Any(row => row.HasCustomConditions))
            throw new NotSupportedException("Typed predicates and external rule groups cannot be serialized.");

         var doc = new Document
         {
            Name = table.Name,
            Version = table.Version,
            HitPolicy = table.HitPolicy.ToString(),
            Aggregation = table.Aggregation.ToString(),
            Columns = table.Columns.Select(c => new Column { Name = c.Name, Type = c.Type }).ToList()
         };
         if (table.HasDefault)
            doc.DefaultOutput = JsonSerializer.SerializeToElement(table.DefaultOutput, Options);
         if (table.OutputPriority.Count != 0)
            doc.OutputPriority = JsonSerializer.SerializeToElement(table.OutputPriority, Options);
         foreach (var row in table.Rows)
         {
            var item = new Row
            {
               Id = row.Id,
               IsEnabled = row.IsEnabled,
               Priority = row.Priority,
               Expressions = row.Expressions.ToList(),
               Output = JsonSerializer.SerializeToElement(row.Output, Options)
            };
            foreach (var group in row.Cells.GroupBy(c => c.Column.Name))
            {
               var values = group.Select(c => c.Condition).ToArray();
               item.Conditions.Add(group.Key, values.Length == 1
                  ? JsonSerializer.SerializeToElement(values[0], Options)
                  : JsonSerializer.SerializeToElement(values, Options));
            }
            doc.Rows.Add(item);
         }
         return JsonSerializer.Serialize(doc, Options);
      }

      private static T ReadOutput<T>(JsonElement element) => element.Deserialize<T>(Options)!;

      private static string? ReadCell(JsonElement element, string type) => element.ValueKind switch
      {
         JsonValueKind.Null => null,
         JsonValueKind.String => element.GetString(),
         JsonValueKind.True when type == "bool" => "true",
         JsonValueKind.False when type == "bool" => "false",
         JsonValueKind.Number when type != "string" && type != "bool" => element.GetRawText(),
         _ => throw new JsonException($"Expected a scalar condition compatible with '{type}'.")
      };

      private static T ParseEnum<T>(string value) where T : struct, Enum
      {
         if (!Enum.TryParse<T>(value, out var result) || !Enum.IsDefined(typeof(T), result) || result.ToString() != value)
            throw new JsonException($"Unsupported {typeof(T).Name} '{value}'.");
         return result;
      }
   }
}
