using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class ConcurrentRegistrationTests
   {
      [Theory]
      [InlineData(true)]
      [InlineData(false)]
      public async Task ValidationKeepsItsSnapshotWhileAnotherThreadReplacesRules(bool requireAll)
      {
         var kernel = new RuleEngine.Kernel();
         var original = new Rule {Expression = requireAll ? "false" : "true"};
         kernel.AddRules(new[] {new Rule {Expression = "f.Value"}, original});

         var token = TestContext.Current.CancellationToken;
         var timeout = TimeSpan.FromSeconds(10);
         var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
         using var resume = new ManualResetEventSlim();
         var fact = new CallbackFact(() =>
         {
            started.TrySetResult();
            if (!resume.Wait(timeout, token))
               throw new TimeoutException("A writer could not complete while a rule was executing.");
            return requireAll;
         });

         bool Validate() => requireAll ? kernel.ValidateAll(fact) : kernel.ValidateAny(fact);
         var inProgress = Task.Run(Validate, token);
         try
         {
            await started.Task.WaitAsync(timeout, token);
            await Task.Run(() =>
            {
               kernel.RemoveRule(original);
               kernel.AddRule(new Rule {Expression = requireAll ? "true" : "false"});
            }, token).WaitAsync(timeout, token);
         }
         finally
         {
            resume.Set();
         }

         Assert.Equal(!requireAll, await inProgress.WaitAsync(timeout, token));
         Assert.Equal(requireAll, Validate());
      }

      [Fact]
      public void ConcurrentWritersPreserveUnrelatedRegistrations()
      {
         var kernel = new RuleEngine.Kernel();
         var rules = Enumerable.Range(0, 128)
            .Select(i => new Rule {Key = i.ToString(), Expression = "true"}).ToArray();

         Parallel.ForEach(rules, kernel.AddRule);
         Assert.All(rules, rule => Assert.True(kernel.ValidateAny(1, rule.Key)));

         Parallel.For(0, rules.Length / 2, i => kernel.RemoveRule(rules[2 * i]));
         for (var i = 0; i < rules.Length; i++)
            Assert.Equal(i % 2 == 1, kernel.ValidateAny(1, rules[i].Key));
      }

      [Fact]
      public void ReadersNeverSeePartOfABatch()
      {
         var kernel = new RuleEngine.Kernel();
         var pass = new Rule {Expression = "true"};
         var fail = new Rule {Expression = "false"};
         var add = new[] {pass, fail};
         var remove = new[] {fail, pass};

         // Only a partial addition or removal could leave the passing rule on its own.
         Parallel.Invoke(
            () =>
            {
               for (var i = 0; i < 500; i++)
               {
                  kernel.AddRules(add);
                  kernel.RemoveRules(remove);
               }
            },
            () =>
            {
               for (var i = 0; i < 500; i++)
                  Assert.False(kernel.ValidateAll(1));
            });

         Assert.False(kernel.ValidateAny(1));
      }

      private sealed class CallbackFact(Func<bool> read)
      {
         public bool Value => read();
      }
   }
}
