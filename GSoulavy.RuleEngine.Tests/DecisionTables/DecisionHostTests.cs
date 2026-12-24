using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using GSoulavy.RuleEngine.DecisionTables;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.DecisionTables
{
   public sealed class DecisionHostTests
   {
      public sealed record Order(decimal Total);

      [Fact]
      public async Task KeyedTablesShareTheKernelAndReturnOnlyPublicDecisions()
      {
         var token = TestContext.Current.CancellationToken;
         var builder = WebApplication.CreateBuilder();
         builder.Logging.ClearProviders();
         builder.WebHost.UseTestServer();
         builder.Services.AddRuleEngine();
         builder.Services.AddKeyedSingleton("shipping", (services, _) =>
            DecisionTable.For<Order, decimal>(services.GetRequiredService<IRuleGroupEngine>())
               .Row("free").When("Total >= 50").Then(0m)
               .Row("other").When("Total < 0").When("PrivateProperty == 1").Then(-1m).Build());
         await using var app = builder.Build();
         app.MapPost("/shipping", (Order order,
            [FromKeyedServices("shipping")] DecisionTable<Order, decimal> table) =>
         {
            var decision = table.Evaluate(order);
            return decision.Status switch
            {
               DecisionStatus.Matched => Results.Ok(decision.Output),
               DecisionStatus.NoMatch => Results.UnprocessableEntity(),
               _ => Results.Problem(statusCode: 500)
            };
         });
         await app.StartAsync(token);
         using var client = app.GetTestClient();
         using var success = await client.PostAsJsonAsync("/shipping", new Order(50m), token);
         Assert.Equal(HttpStatusCode.OK, success.StatusCode);
         Assert.Equal(0m, await success.Content.ReadFromJsonAsync<decimal>(token));
         using var missing = await client.PostAsJsonAsync("/shipping", new Order(1m), token);
         Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
         using var error = await client.PostAsJsonAsync("/shipping", new Order(-1m), token);
         Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
         Assert.DoesNotContain("PrivateProperty", await error.Content.ReadAsStringAsync(token));
         Assert.True(app.Services.GetRequiredService<RuleEngine.Kernel>().GetCacheStatistics().Hits > 0);
      }
   }
}
