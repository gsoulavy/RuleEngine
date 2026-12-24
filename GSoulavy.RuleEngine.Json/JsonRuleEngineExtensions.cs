using System;
using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GSoulavy.RuleEngine.Json
{
   public static class JsonRuleEngineExtensions
   {
      private static readonly Encoding StrictUtf8 = new UTF8Encoding(true, true);

      /// <summary>Parse, compile and atomically replace the entire set only on success.</summary>
      public static JsonReloadResult ReloadJson<T>(this IParameterizedRuleEngine engine, string json,
         object? parameters = null)
      {
         if (engine == null)
            throw new ArgumentNullException(nameof(engine));

         JsonRuleSet document;
         try
         {
            document = JsonRuleSet.Parse(json);
         }
         catch (JsonException ex)
         {
            return new JsonReloadResult(ex);
         }

         var published = engine.TryReplaceRules<T>(document.Rules, out var report, parameters);
         return new JsonReloadResult(document, published, report);
      }

      /// <summary>Read a UTF-8 file and perform a checked replacement.</summary>
      public static JsonReloadResult ReloadJsonFile<T>(this IParameterizedRuleEngine engine, string path,
         object? parameters = null)
      {
         if (engine == null)
            throw new ArgumentNullException(nameof(engine));

         var failure = ReadFile(path, out var json);
         return failure ?? engine.ReloadJson<T>(json, parameters);
      }

      /// <summary>
      /// Load immediately and poll for content changes until canceled. Reads, checks and notifications
      /// are sequential. The caller owns the returned task and any exceptions from the callback.
      /// </summary>
      public static async Task WatchJsonFileAsync<T>(this IParameterizedRuleEngine engine, string path,
         TimeSpan interval, Action<JsonReloadResult> onReload, CancellationToken cancellationToken,
         object? parameters = null)
      {
         if (engine == null)
            throw new ArgumentNullException(nameof(engine));
         if (onReload == null)
            throw new ArgumentNullException(nameof(onReload));
         if (interval.TotalMilliseconds < 1 || interval.TotalMilliseconds > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(interval));

         // Resolve once so a change to the process working directory cannot redirect the watcher.
         var fullPath = Path.GetFullPath(path);
         string? previous = null;
         var unreadable = false;
         while (true)
         {
            cancellationToken.ThrowIfCancellationRequested();
            var failure = ReadFile(fullPath, out var json);
            if (failure != null)
            {
               if (!unreadable)
                  onReload(failure);
               unreadable = true;
            }
            else if (unreadable || json != previous)
            {
               onReload(engine.ReloadJson<T>(json, parameters));
               previous = json;
               unreadable = false;
            }

            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
         }
      }

      private static JsonReloadResult? ReadFile(string path, out string json)
      {
         try
         {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(file, StrictUtf8, detectEncodingFromByteOrderMarks: false);
            json = reader.ReadToEnd();
            return null;
         }
         catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                    ex is SecurityException || ex is DecoderFallbackException)
         {
            json = string.Empty;
            return new JsonReloadResult(ex);
         }
      }
   }
}
