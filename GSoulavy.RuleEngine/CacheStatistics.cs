namespace GSoulavy.RuleEngine
{
   /// <summary>Cache activity for one kernel since its creation, sampled under the cache lock.</summary>
   public sealed class CacheStatistics
   {
      public int Capacity { get; }
      public int Count { get; }
      public int PendingCount { get; }
      public long Hits { get; }
      public long Misses { get; }
      public long CompilationFailures { get; }
      public long Evictions { get; }

      internal CacheStatistics(int capacity, int count, int pendingCount, long hits, long misses,
         long compilationFailures, long evictions)
      {
         Capacity = capacity;
         Count = count;
         PendingCount = pendingCount;
         Hits = hits;
         Misses = misses;
         CompilationFailures = compilationFailures;
         Evictions = evictions;
      }
   }
}
