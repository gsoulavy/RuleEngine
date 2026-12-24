using System;
using System.Linq.Dynamic.Core.Exceptions;
using System.Threading.Tasks;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Kernel
{
   public class CacheStatisticsTests
   {
      [Fact]
      public void StatisticsTrackReuseCompilationFailuresAndEvictionsAcrossApis()
      {
         var kernel = new RuleEngine.Kernel(expressionCacheCapacity: 1);
         var initial = kernel.GetCacheStatistics();
         Assert.False(Assert.Single(kernel.ValidateDetailed(1, "f > 0").Results).CacheHit);
         Assert.True(kernel.Validate(2, "f > 0"));
         Assert.Throws<ParseException>(() => kernel.Compile<int, bool>("f >"));
         Assert.True(Assert.Single(kernel.ValidateDetailed(3, "f > 0").Results).CacheHit);
         Assert.Throws<DivideByZeroException>(() => kernel.Evaluate<int, int>(0, "10 / f"));

         var stats = kernel.GetCacheStatistics();
         Assert.Equal(0, initial.Count);
         Assert.Equal(0, initial.Misses);
         Assert.Equal(1, stats.Capacity);
         Assert.Equal(1, stats.Count);
         Assert.Equal(0, stats.PendingCount);
         Assert.Equal(2, stats.Hits);
         Assert.Equal(3, stats.Misses);
         Assert.Equal(1, stats.CompilationFailures);
         Assert.Equal(1, stats.Evictions);
      }

      [Fact]
      public void ConcurrentCompilationCountsOnlyOneMissPerExpression()
      {
         var kernel = new RuleEngine.Kernel();
         Parallel.For(0, 100, i => kernel.Validate(i, "f > 0"));

         var stats = kernel.GetCacheStatistics();
         Assert.Equal(1, stats.Misses);
         Assert.Equal(99, stats.Hits);
         Assert.Equal(1, stats.Count);
         Assert.Equal(0, stats.PendingCount);
         Assert.Equal(0, stats.CompilationFailures);
      }
   }
}
