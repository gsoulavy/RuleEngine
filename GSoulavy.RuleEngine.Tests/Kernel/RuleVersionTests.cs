using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GSoulavy.RuleEngine.Json;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class RuleVersionTests
   {
      private static RuleSetVersion<int> Version(string label, string expression, bool enabled = true)
         => new RuleSetVersion<int>("spend", label, RuleSet.For<int>()
            .Rule("MINIMUM").When(expression).WithMessage("Too low").Enabled(enabled).Build());

      [Fact]
      public void SimulationAndComparisonNeverActivateOrModifyLiveRules()
      {
         var engine = new RuleEngine.Kernel();
         var original = engine.RegisterRule(new Rule {Key = "spend", Expression = "f >= @Min"});
         engine.AddRule(new Rule {Key = "other", Expression = "false"});
         var current = RuleSetVersion<int>.FromEngine(engine, "spend", "1", "SPEND");
         var document = JsonRuleSet.Parse("""
            {"schemaVersion":1,"name":"spend","version":"2","rules":[
             {"code":"NEW","expression":"f >= @Min","failureMessage":"Below revised threshold"}]}
            """);
         var proposed = document.ToVersion<int>(engine);
         document.Version = "3";
         document.Rules[0].Expression = "true";
         var enumerations = 0;
         IEnumerable<int> ReadOnce()
         {
            Assert.Equal(1, ++enumerations);
            yield return 29000;
            yield return 30000;
            yield return 35000;
            yield return 40000;
         }
         var baseline = new {Min = 30000};
         var token = TestContext.Current.CancellationToken;
         var impact = current.Compare(proposed, ReadOnce(), baseline, new {Min = 35000}, token);
         Assert.Equal(1, enumerations);
         Assert.Equal(4, impact.Current.TotalCount);
         Assert.Equal(3, impact.Current.PassedCount);
         Assert.Equal(2, impact.Proposed.PassedCount);
         Assert.Equal(2, impact.Proposed.FailedCount);
         Assert.Equal("2", impact.Proposed.Version);
         Assert.Equal(-0.25, impact.PassRateDelta);
         Assert.Equal(1, impact.ChangedDecisionCount);
         Assert.Equal(1, impact.NewlyFailedCount);
         Assert.Equal(0, impact.NewlyPassedCount);
         var change = Assert.Single(impact.Changes);
         Assert.Equal(1, change.Index);
         Assert.Equal(original, Assert.Single(change.Current.Results).RuleId);
         var rejected = Assert.Single(change.Proposed.Results);
         Assert.Equal("NEW", rejected.Code);
         Assert.Equal("Below revised threshold", rejected.FailureMessage);
         Assert.Equal(original, Assert.Single(engine.GetRules("spend")).Id);
         Assert.True(engine.ValidateAll(30000, "spend", baseline));
         Assert.Equal(2, engine.RuleCount);
         Assert.Empty(current.Compare(proposed, new[] {30000}, baseline, cancellationToken: token).Changes);

         engine.ClearRules();
         Assert.Equal(1, current.Simulate(new[] {30000}, baseline, token).PassedCount);
      }

      [Fact]
      public void ImpactSeparatesStatusTransitionsFromBusinessDecisionsAndPreservesOrder()
      {
         var calls = new List<int>();
         var before = new RuleSetVersion<int>("spend", "v1", RuleSet.For<int>()
            .Rule("A").When(x => { calls.Add(x); return x < 2; }).Build());
         var after = new RuleSetVersion<int>("spend", "v2", RuleSet.For<int>()
            .Rule("B").When(x => { calls.Add(-x); return 10 / x < 10; }).Build());
         var token = TestContext.Current.CancellationToken;
         var report = before.Compare(after, new[] {0, 1, 2}, cancellationToken: token);
         Assert.Equal(new[] {0, 0, 1, -1, 2, -2}, calls);
         Assert.Equal(1, report.NewlyPassedCount);
         Assert.Equal(1, report.NewlyFailedCount);
         Assert.Equal(2, report.ChangedDecisionCount);
         Assert.Equal(new[] {0, 1, 2}, report.Changes.Select(c => c.Index));
         Assert.Equal(1, report.Proposed.ErrorCount);
         Assert.Equal(1, report.Proposed.PassedCount);
         Assert.Equal(1, report.Proposed.FailedCount);
         Assert.Equal(1d / 3, report.Proposed.PassRate);
         Assert.Equal(RuleErrorStage.Evaluation, Assert.Single(report.Changes[0].Proposed.Results).Error?.Stage);

         var disabled = Version("v3", "true", false);
         var none = before.Compare(disabled, new[] {1, 2}, cancellationToken: token);
         Assert.Equal(2, none.Proposed.NoMatchingRulesCount);
         Assert.Equal(0, none.ChangedDecisionCount);
         Assert.Equal(2, none.Changes.Count);
         var empty = disabled.Simulate(Array.Empty<int>(), cancellationToken: token);
         Assert.Equal(0, empty.PassRate);
         Assert.Empty(empty.Results);
      }

      [Fact]
      public void InvalidCandidatesAndRejectedRollbacksLeaveHistoryAndCurrentRevisionIntact()
      {
         var history = new RuleSetHistory<int>("spend");
         var initial = Version("v1", "f >= @Min");
         Assert.Null(history.Active);
         Assert.True(history.TryPublish(initial, out var check, new {Min = 3}));
         Assert.True(check.IsCheck);
         var snapshot = history.GetVersions();
         var rejected = Version("v2", "f >", false);
         Assert.False(history.TryPublish(rejected, out var error));
         Assert.Equal(ValidationStatus.Error, error.Status);
         Assert.Same(initial, history.Active);
         Assert.Single(history.GetVersions());
         Assert.Throws<InvalidOperationException>(() => history.TryPublish(Version("v1", "true"), out _));
         var second = Version("v2", "f > 0");
         Assert.True(history.TryPublish(second, out _));
         Assert.Same(second, history.Active);
         Assert.Single(snapshot);
         Assert.False(history.TryActivate("v1", out var unbound));
         Assert.False(unbound.IsValid);
         Assert.Same(second, history.Active);
         Assert.True(history.TryActivate("v1", out _, new {Min = 5}));
         Assert.Same(initial, history.Active);
         Assert.Equal(new[] {initial, second}, history.GetVersions());
         Assert.Throws<KeyNotFoundException>(() => history.TryActivate("V1", out _));
         Assert.Same(initial, history.Active);
      }

      [Fact]
      public async Task CompetingPublishersCannotOverwriteTheSameLabel()
      {
         var history = new RuleSetHistory<int>("spend");
         var token = TestContext.Current.CancellationToken;
         var attempts = Enumerable.Range(0, 12).Select(i => Task.Run(() =>
         {
            var candidate = Version("v1", $"f > {i}");
            try
            {
               Assert.True(history.TryPublish(candidate, out _));
               return candidate;
            }
            catch (InvalidOperationException)
            {
               return null;
            }
         }, token));
         var published = await Task.WhenAll(attempts);
         var winner = Assert.Single(published, version => version != null);
         Assert.Same(winner, history.Active);
         Assert.Same(winner, Assert.Single(history.GetVersions()));
      }

      [Fact]
      public void CancellationAndInvalidIdentitiesCannotMutateLiveState()
      {
         var current = Version("a", "true");
         var other = new RuleSetVersion<int>("other", "b", current.Rules);
         var history = new RuleSetHistory<int>("spend");
         Assert.Throws<ArgumentException>(() => history.TryPublish(other, out _));
         Assert.Throws<ArgumentException>(() =>
            current.Compare(other, new[] {1}, cancellationToken: TestContext.Current.CancellationToken));
         Assert.Throws<ArgumentException>(() => Version(" ", "true"));
         var document = JsonRuleSet.Parse("""{"schemaVersion":1,"rules":[{"expression":"true"}]}""");
         Assert.Throws<JsonException>(() => document.ToVersion<int>());
         using var stop = new CancellationTokenSource();
         var cancel = new RuleSetVersion<int>("spend", "c", RuleSet.For<int>()
            .Rule("STOP").When(x => { stop.Cancel(); return true; }).Build());
         var invoked = false;
         var next = new RuleSetVersion<int>("spend", "d", RuleSet.For<int>()
            .Rule("NEXT").When(x => { invoked = true; return true; }).Build());
         Assert.Throws<OperationCanceledException>(() =>
            cancel.Compare(next, new[] {1}, cancellationToken: stop.Token));
         Assert.False(invoked);
         Assert.Throws<OperationCanceledException>(() =>
            next.Simulate(Array.Empty<int>(), cancellationToken: stop.Token));
         Assert.Null(history.Active);
      }
   }
}
