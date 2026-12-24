using System;
using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;

namespace GSoulavy.RuleEngine.DecisionTables.Json
{
   public sealed class DecisionReloadResult
   {
      public bool Succeeded => Error == null && Analysis?.IsValid == true;
      public string? Error { get; }
      public DecisionAnalysis? Analysis { get; }

      internal DecisionReloadResult(string? error, DecisionAnalysis? analysis = null)
      {
         Error = error;
         Analysis = analysis;
      }
   }

   public static class DecisionTableReload
   {
      private static readonly Encoding StrictUtf8 = new UTF8Encoding(true, true);

      public static DecisionReloadResult ReloadJson<TInput, TOutput>(this DecisionTableHistory<TInput, TOutput> history,
         string json, object? parameters = null, IRuleGroupEngine? engine = null)
      {
         if (history == null)
            throw new ArgumentNullException(nameof(history));
         if (json == null)
            throw new ArgumentNullException(nameof(json));
         try
         {
            var candidate = JsonDecisionTable.Parse<TInput, TOutput>(json, engine);
            var published = history.TryPublish(candidate, out var analysis, parameters);
            return new DecisionReloadResult(published ? null : "Table analysis failed.", analysis);
         }
         catch (Exception ex) when (ex is JsonException || ex is ArgumentException ||
                                    ex is InvalidOperationException || ex is NotSupportedException)
         {
            return new DecisionReloadResult(ex.Message);
         }
      }

      public static DecisionReloadResult ReloadJsonFile<TInput, TOutput>(this DecisionTableHistory<TInput, TOutput> history,
         string path, object? parameters = null, IRuleGroupEngine? engine = null)
      {
         if (history == null)
            throw new ArgumentNullException(nameof(history));
         try
         {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(stream, StrictUtf8, detectEncodingFromByteOrderMarks: false);
            return history.ReloadJson(reader.ReadToEnd(), parameters, engine);
         }
         catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                    ex is SecurityException || ex is DecoderFallbackException)
         {
            return new DecisionReloadResult(ex.Message);
         }
      }
   }
}
