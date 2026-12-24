using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class RuleManagementTests
   {
      private readonly IRuleEngine _engine = new RuleEngine.Kernel();

      [Fact]
      public void IdenticalRegistrationsCanBeEditedAndRemovedIndependently()
      {
         var input = new Rule {Key = "age", Expression = "f > 10"};
         var first = _engine.RegisterRule(input);
         var second = _engine.RegisterRule(input);
         var before = _engine.GetRules();
         Assert.NotEqual(first, second);

         Assert.True(_engine.SetRuleEnabled(first, false));
         var replacement = new Rule {Key = "updated", Expression = "f > 20"};
         Assert.True(_engine.UpdateRule(first, replacement));
         replacement.Key = "changed";
         replacement.Expression = "false";

         var after = _engine.GetRules();
         Assert.Equal(new[] {first, second}, after.Select(r => r.Id));
         Assert.Equal("updated", after[0].Key);
         Assert.Equal("f > 20", after[0].Expression);
         Assert.False(after[0].IsEnabled);
         Assert.True(before[0].IsEnabled);
         Assert.Equal("age", before[0].Key);
         Assert.Throws<NotSupportedException>(() => ((IList<RuleInfo>)before).Clear());

         Assert.True(_engine.RemoveRule(second));
         Assert.False(_engine.RemoveRule(second));
         Assert.False(_engine.UpdateRule(second, input));
         Assert.False(_engine.SetRuleEnabled(second, true));
         Assert.Equal(1, _engine.RuleCount);
         _engine.RemoveRule(replacement);
         Assert.Empty(_engine.GetRules());
      }

      [Fact]
      public void DisabledRegistrationsAreListedButExcludedFromValidation()
      {
         var id = _engine.RegisterRule(new Rule {Expression = "true"});
         Assert.True(_engine.SetRuleEnabled(id, false));
         Assert.False(_engine.ValidateAny(1));
         Assert.False(_engine.ValidateAll(1));
         Assert.False(Assert.Single(_engine.GetRules()).IsEnabled);
         Assert.True(_engine.SetRuleEnabled(id, true));
         Assert.True(_engine.ValidateAny(1));
         Assert.True(_engine.ValidateAll(1));

         var broken = _engine.RegisterRule(new Rule {Expression = "f >"});
         _engine.SetRuleEnabled(broken, false);
         Assert.True(_engine.ValidateAll(1));
         Assert.Single(_engine.ValidateAllDetailed(1).Results);
      }

      [Fact]
      public void KeyedRemovalIncludesAllCaseVariantsAndPreservesUnrelatedRules()
      {
         _engine.AddRules(new[]
         {
            new Rule {Expression = "true"},
            new Rule {Key = "other", Expression = "true"},
            new Rule {Key = "A", Expression = "true"},
            new Rule {Key = "a", Expression = "false"},
            new Rule {Key = "a", Expression = "true"}
         });

         Assert.Equal(3, _engine.GetRules("a").Count);
         Assert.Throws<ArgumentNullException>("key", () => _engine.RemoveRulesByKey(null!));
         Assert.Equal(3, _engine.RemoveRulesByKey("a"));
         Assert.Equal(0, _engine.RemoveRulesByKey("a"));
         Assert.Equal(new string?[] {null, "other"}, _engine.GetRules().Select(r => r.Key));
         Assert.Equal(2, _engine.ClearRules());
         Assert.Equal(0, _engine.ClearRules());
         Assert.False(_engine.ValidateAll(1));
      }

      [Fact]
      public void InvalidUpdatesAndReplacementsLeaveExistingRegistrationsUntouched()
      {
         var original = new Rule {Expression = "true"};
         var id = _engine.RegisterRule(original);

         Assert.Throws<ArgumentNullException>("replacement", () => _engine.UpdateRule(id, null!));
         Assert.Throws<ArgumentException>("replacement", () => _engine.UpdateRule(id, new Rule()));
         Assert.Throws<ArgumentNullException>("rules", () => _engine.ReplaceRules(null!));
         Assert.Throws<ArgumentException>("rules", () => _engine.ReplaceRules(new[] {original, new Rule()}));
         Assert.Throws<InvalidOperationException>(() => _engine.ReplaceRules(ThrowAfterFirst()));
         Assert.Equal(id, Assert.Single(_engine.GetRules()).Id);

         _engine.ReplaceRules(new[] {original});
         Assert.NotEqual(id, Assert.Single(_engine.GetRules()).Id);
         _engine.ReplaceRules(Array.Empty<IRule>());
         Assert.Empty(_engine.GetRules());

         static IEnumerable<IRule> ThrowAfterFirst()
         {
            yield return new Rule {Expression = "false"};
            throw new InvalidOperationException();
         }
      }

      [Fact]
      public void ConcurrentEditsToDifferentRegistrationsDoNotLoseUpdates()
      {
         var ids = Enumerable.Range(0, 64)
            .Select(_ => _engine.RegisterRule(new Rule {Expression = "false"})).ToArray();

         Parallel.For(0, ids.Length, i =>
         {
            _engine.UpdateRule(ids[i], new Rule {Key = i.ToString(), Expression = "true"});
            _engine.SetRuleEnabled(ids[i], i % 2 == 0);
         });

         var rules = _engine.GetRules();
         Assert.Equal(ids, rules.Select(rule => rule.Id));
         for (var i = 0; i < rules.Count; i++)
         {
            Assert.Equal(i.ToString(), rules[i].Key);
            Assert.Equal(i % 2 == 0, rules[i].IsEnabled);
         }
      }
   }
}
