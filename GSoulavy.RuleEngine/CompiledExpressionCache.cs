using System;
using System.Collections.Generic;
using System.Linq.Dynamic.Core;
using System.Linq.Expressions;

namespace GSoulavy.RuleEngine
{
   internal sealed class CompiledExpressionCache
   {
      private static readonly ParsingConfig RuleParsingConfig = new ParsingConfig
      {
         IsCaseSensitive = false,
         DisallowNewKeyword = true,
         SupportCastingToFullyQualifiedTypeAsString = false,
         AllowEqualsAndToStringMethodsOnObject = false
      };

      private readonly int _capacity;
      private readonly Dictionary<(string Rule, Type Signature), LinkedListNode<Entry>> _entries =
         new Dictionary<(string Rule, Type Signature), LinkedListNode<Entry>>();
      private readonly LinkedList<Entry> _recency = new LinkedList<Entry>();
      private long _hits;
      private long _misses;
      private long _compilationFailures;
      private long _evictions;

      public CompiledExpressionCache(int capacity)
      {
         _capacity = capacity;
      }

      public CacheStatistics GetStatistics()
      {
         lock (_entries)
         {
            return new CacheStatistics(_capacity, _recency.Count, _entries.Count - _recency.Count,
               _hits, _misses, _compilationFailures, _evictions);
         }
      }

      public Func<T, TR> GetOrCompile<T, TR>(string rule, out bool cacheHit)
      {
         var key = (rule, typeof(Func<T, TR>));
         LinkedListNode<Entry> node;
         lock (_entries)
         {
            cacheHit = _entries.TryGetValue(key, out node);
            if (!cacheHit)
            {
               _misses++;
               node = new LinkedListNode<Entry>(CreateEntry<T, TR>(rule));
               _entries.Add(key, node);
            }
            else
            {
               // A concurrent caller reusing a pending compilation counts as a hit.
               _hits++;
               if (node.List != null)
               {
                  if (node != _recency.First)
                  {
                     _recency.Remove(node);
                     _recency.AddFirst(node);
                  }
                  return (Func<T, TR>)node.Value.Function.Value;
               }
            }
         }

         // Share the pending compilation without holding the cache lock during parsing.
         try
         {
            return (Func<T, TR>)node.Value.Function.Value;
         }
         finally
         {
            FinishCompilation(node);
         }
      }

      private void FinishCompilation(LinkedListNode<Entry> node)
      {
         lock (_entries)
         {
            // Another caller may already have added, evicted or replaced this entry.
            var key = node.Value.Key;
            if (node.List != null || !_entries.TryGetValue(key, out var current) || current != node)
               return;

            if (!node.Value.Function.IsValueCreated)
            {
               _compilationFailures++;
               _entries.Remove(key);
               return;
            }

            _recency.AddFirst(node);
            if (_recency.Count > _capacity)
            {
               _evictions++;
               _entries.Remove(_recency.Last.Value.Key);
               _recency.RemoveLast();
            }
         }
      }

      private static Entry CreateEntry<T, TR>(string rule)
      {
         return new Entry((rule, typeof(Func<T, TR>)), () =>
         {
            var parameter = Expression.Parameter(typeof(T), "f");
            var lambda = (Expression<Func<T, TR>>)DynamicExpressionParser.ParseLambda(
               typeof(Func<T, TR>), RuleParsingConfig, new[] {parameter}, typeof(TR), rule);
            return lambda.Compile();
         });
      }

      private sealed class Entry
      {
         public (string Rule, Type Signature) Key { get; }
         public Lazy<Delegate> Function { get; }

         public Entry((string Rule, Type Signature) key, Func<Delegate> compile)
         {
            Key = key;
            Function = new Lazy<Delegate>(compile);
         }
      }
   }
}
