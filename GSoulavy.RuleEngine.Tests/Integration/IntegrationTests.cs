using System;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using GSoulavy.RuleEngine.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Integration
{
   public class IntegrationTests
   {
      public sealed record Applicant(int Age);

      [Fact]
      public void RegistrationsShareOneKernelPerProviderAndPreserveUserServices()
      {
         var calls = 0;
         var services = new ServiceCollection();
         services.AddRuleEngine(options =>
         {
            options.ExpressionCacheCapacity = 17;
            options.CaseSensitiveRuleKeys = true;
            options.Initialize = kernel =>
            {
               calls++;
               kernel.AddRule(new Rule {Key = "Adults", Expression = "Age >= 18"});
            };
         });
         services.AddRuleEngine();
         services.AddRuleSet<Applicant>(rules => rules.Rule("AGE").When("Age >= 18").Build());
         using var provider = services.BuildServiceProvider(validateScopes: true);
         using var scope = provider.CreateScope();
         var kernel = provider.GetRequiredService<RuleEngine.Kernel>();
         Assert.Same(kernel, scope.ServiceProvider.GetRequiredService<IKernel>());
         Assert.Same(kernel, provider.GetRequiredService<IRuleEngine>());
         Assert.Same(kernel, provider.GetRequiredService<IParameterizedRuleEngine>());
         Assert.Same(kernel, provider.GetRequiredService<IRuleGroupEngine>());
         Assert.Single(provider.GetServices<IRuleEngine>());
         Assert.Equal(1, calls);
         Assert.Empty(kernel.GetRules("adults"));
         var rules = provider.GetRequiredService<RuleSet<Applicant>>();
         Assert.True(rules.Validate(new Applicant(18)));
         Assert.Equal(17, kernel.GetCacheStatistics().Capacity);
         Assert.True(Assert.Single(kernel.ValidateAllDetailed(new Applicant(18)).Results).CacheHit);
         using var second = services.BuildServiceProvider();
         Assert.NotSame(kernel, second.GetRequiredService<IKernel>());
         Assert.Equal(2, calls);

         var custom = new RuleEngine.Kernel();
         using var existing = new ServiceCollection().AddSingleton<IRuleEngine>(custom)
            .AddRuleEngine().BuildServiceProvider();
         Assert.Same(custom, existing.GetRequiredService<IRuleEngine>());
         Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ServiceCollection().AddRuleEngine(o => o.ExpressionCacheCapacity = 0));
      }

      [Fact]
      public async Task EndpointsUseBoundArgumentsCurrentRulesAndSafeHttpErrors()
      {
         var token = TestContext.Current.CancellationToken;
         var builder = WebApplication.CreateBuilder();
         builder.Logging.ClearProviders();
         builder.WebHost.UseTestServer();
         builder.Services.AddRuleEngine();
         builder.Services.AddRuleSet<Applicant>(rules => rules
            .Rule("AGE").When(a => a.Age >= 18).WithMessage("Must be 18")
            .Rule("AGE").When(a => a.Age >= 16).WithMessage("Must be 16")
            .Rule("INTERNAL").When(_ => false).WithSeverity(RuleSeverity.Warning).WithMessage("Internal note")
            .AddGroup(RuleGroup.Any(Rule.When("false"), Rule.When("true"))).Build());
         await using var app = builder.Build();
         var called = 0;
         app.MapPost("/typed/{id:int}", (int id, Applicant applicant) => { called++; return id; })
            .WithRuleSetValidation<Applicant>();
         app.MapPost("/registered", (Applicant applicant) => { called++; return applicant; })
            .WithRuleValidation<Applicant>("Age", http => new {Min = int.Parse(http.Request.Headers["Min"].ToString())});
         await app.StartAsync(token);
         using var client = app.GetTestClient();
         client.DefaultRequestHeaders.Add("Min", "21");

         using var denied = await client.PostAsJsonAsync("/typed/5", new Applicant(15), token);
         Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
         var body = await denied.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(token);
         Assert.NotNull(body);
         Assert.Single(body.Errors);
         Assert.Equal(new[] {"Must be 18", "Must be 16"}, body.Errors["AGE"]);
         Assert.Equal(0, called);

         using var allowed = await client.PostAsJsonAsync("/typed/5", new Applicant(18), token);
         Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
         Assert.Equal(1, called);

         var engine = app.Services.GetRequiredService<IParameterizedRuleEngine>();
         using var empty = await client.PostAsJsonAsync("/registered", new Applicant(21), token);
         Assert.Equal(HttpStatusCode.InternalServerError, empty.StatusCode);
         var loaded = engine.ReloadJson<Applicant>("""
            {"schemaVersion":1,"rules":[
              {"key":"age","expression":"Age >= @Min","code":"ADULT"},
              {"key":"other","expression":"false"}]}
            """, new {Min = 18});
         Assert.True(loaded.Succeeded);
         using var young = await client.PostAsJsonAsync("/registered", new Applicant(20), token);
         Assert.Equal(HttpStatusCode.BadRequest, young.StatusCode);
         using var adult = await client.PostAsJsonAsync("/registered", new Applicant(21), token);
         Assert.Equal(HttpStatusCode.OK, adult.StatusCode);

         engine.ReplaceRules(new[] {new Rule {Key = "Age", Expression = "SensitiveMember > 0", Code = "SECRET"}});
         using var technical = await client.PostAsJsonAsync("/registered", new Applicant(18), token);
         Assert.Equal(HttpStatusCode.InternalServerError, technical.StatusCode);
         var error = await technical.Content.ReadAsStringAsync(token);
         Assert.DoesNotContain("SensitiveMember", error);
         Assert.DoesNotContain("SECRET", error);
         Assert.DoesNotContain("ParseException", error);
         Assert.Equal(2, called);
      }

      [Fact]
      public async Task NegatedRulesYieldGenericBusinessErrorsWithoutLeakingExpressions()
      {
         var token = TestContext.Current.CancellationToken;
         var builder = WebApplication.CreateBuilder();
         builder.Logging.ClearProviders();
         builder.WebHost.UseTestServer();
         builder.Services.AddRuleSet<Applicant>(rules => rules.AddGroup(RuleGroup.Not(Rule.When("Age < 18"))).Build());
         await using var app = builder.Build();
         app.MapPost("/", (Applicant applicant) => Results.Ok()).WithRuleSetValidation<Applicant>();
         await app.StartAsync(token);
         using var client = app.GetTestClient();
         using var result = await client.PostAsJsonAsync("/", new Applicant(15), token);
         Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
         var details = await result.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(token);
         Assert.Equal("Validation failed.", Assert.Single(details!.Errors["$"]));
      }
   }
}
