using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GSoulavy.RuleEngine;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.AspNetCore.Builder
{
   public static class RuleEngineEndpointExtensions
   {
      /// <summary>Apply the enabled rules registered on the shared kernel, optionally filtered by key.</summary>
      public static RouteHandlerBuilder WithRuleValidation<T>(this RouteHandlerBuilder builder, string? key = null,
         Func<HttpContext, object?>? parameters = null)
         => AddFilter<T>(builder, (http, fact) =>
         {
            var engine = http.RequestServices.GetRequiredService<IParameterizedRuleEngine>();
            var report = engine.ValidateAllDetailed(fact, key, parameters?.Invoke(http));
            return Rejection(report.Status, report.Failures);
         });

      /// <summary>Apply the injected RuleSet of T to the handler's T argument.</summary>
      public static RouteHandlerBuilder WithRuleSetValidation<T>(this RouteHandlerBuilder builder,
         Func<HttpContext, object?>? parameters = null)
         => AddFilter<T>(builder, (http, fact) =>
         {
            var rules = http.RequestServices.GetRequiredService<RuleSet<T>>();
            var report = rules.ValidateDetailed(fact, parameters?.Invoke(http));
            // Only direct required failures of an All group are unambiguous reasons to reject.
            // A false leaf in a passing Any or Not branch is not a validation error.
            var failures = rules.Root.Operator == RuleOperator.All
               ? report.Children.Where(child => child.Status == ValidationStatus.Failed)
                  .Select(child => child.Result).OfType<RuleResult>()
               : Enumerable.Empty<RuleResult>();
            return Rejection(report.Status, failures);
         });

      private static RouteHandlerBuilder AddFilter<T>(RouteHandlerBuilder builder,
         Func<HttpContext, T, IResult?> validate)
      {
         ArgumentNullException.ThrowIfNull(builder);
         return builder.AddEndpointFilterFactory((context, next) =>
         {
            var matches = context.MethodInfo.GetParameters()
               .Where(parameter => parameter.ParameterType == typeof(T)).ToArray();
            if (matches.Length != 1)
               throw new InvalidOperationException($"Expected exactly one handler argument of type {typeof(T)}.");
            var index = matches[0].Position;

            return invocation =>
            {
               var error = invocation.Arguments[index] is T fact
                  ? validate(invocation.HttpContext, fact)
                  : Results.ValidationProblem(new Dictionary<string, string[]> {["$"] = new[] {"A value is required."}});
               return error == null ? next(invocation) : ValueTask.FromResult<object?>(error);
            };
         });
      }

      private static IResult? Rejection(ValidationStatus status, IEnumerable<RuleResult> failures)
      {
         if (status == ValidationStatus.Passed)
            return null;
         if (status != ValidationStatus.Failed)
            return Results.Problem(statusCode: StatusCodes.Status500InternalServerError,
               title: "Rule validation could not be completed.");

         var errors = failures.Where(rule => rule.Severity == RuleSeverity.Error)
            .GroupBy(rule => string.IsNullOrWhiteSpace(rule.Code) ? "$" : rule.Code)
            .ToDictionary(group => group.Key, group => group.Select(rule =>
               string.IsNullOrWhiteSpace(rule.FailureMessage) ? "Validation failed." : rule.FailureMessage).ToArray());
         if (errors.Count == 0)
            errors["$"] = new[] {"Validation failed."};
         return Results.ValidationProblem(errors);
      }
   }
}
