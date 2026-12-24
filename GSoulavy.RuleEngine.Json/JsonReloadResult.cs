using System;

namespace GSoulavy.RuleEngine.Json
{
   /// <summary>Outcome of one attempt. Read and format failures precede the compilation report.</summary>
   public sealed class JsonReloadResult
   {
      public bool Succeeded { get; }
      public string? Name { get; }
      public string? Version { get; }
      public ValidationResult? Report { get; }
      public Exception? Error { get; }

      internal JsonReloadResult(Exception error)
      {
         Error = error;
      }

      internal JsonReloadResult(JsonRuleSet document, bool succeeded, ValidationResult report)
      {
         Name = document.Name;
         Version = document.Version;
         Succeeded = succeeded;
         Report = report;
      }
   }
}
