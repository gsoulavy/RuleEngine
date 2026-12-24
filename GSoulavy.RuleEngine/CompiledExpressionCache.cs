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
      private readonly Dictionary<(string Rule, Type Signature, ParameterSchema Schema), LinkedListNode<Entry>> _entries =
         new Dictionary<(string Rule, Type Signature, ParameterSchema Schema), LinkedListNode<Entry>>();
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

      // Direct evaluations use this value type. Only Compile needs a delegate bound to a caller's values.
      internal readonly struct BoundExpression<T, TR>
      {
         private readonly Delegate _function;
         private readonly object? _values;

         public BoundExpression(Delegate function, object? values)
         {
            _function = function;
            _values = values;
         }

         public TR Invoke(T fact) => _function is Func<T, TR> plain
            ? plain(fact)
            : ((Func<T, object?, TR>)_function)(fact, _values);

         public Func<T, TR> AsDelegate() => _function as Func<T, TR> ?? Invoke;
      }

      public BoundExpression<T, TR> GetOrCompile<T, TR>(string rule, RuleParameters parameters, out bool cacheHit)
      {
         var function = GetDelegate<T, TR>(rule, parameters.Schema, out cacheHit);
         return new BoundExpression<T, TR>(function, parameters.Values);
      }

      private Delegate GetDelegate<T, TR>(string rule, ParameterSchema schema, out bool cacheHit)
      {
         var key = (rule, typeof(Func<T, TR>), schema);
         LinkedListNode<Entry> node;
         lock (_entries)
         {
            cacheHit = _entries.TryGetValue(key, out node);
            if (!cacheHit)
            {
               _misses++;
               node = new LinkedListNode<Entry>(CreateEntry<T, TR>(rule, schema));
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
                  return node.Value.Function.Value;
               }
            }
         }

         // Share the pending compilation without holding the cache lock during parsing.
         try
         {
            return node.Value.Function.Value;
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

      private static Entry CreateEntry<T, TR>(string rule, ParameterSchema schema)
      {
         return new Entry((rule, typeof(Func<T, TR>), schema), () =>
         {
            var parameter = Expression.Parameter(typeof(T), "f");
            if (schema.IsEmpty && rule.IndexOf('@') < 0)
               return DynamicExpressionParser.ParseLambda(
                  typeof(Func<T, TR>), RuleParsingConfig, new[] {parameter}, typeof(TR), rule).Compile();

            var values = Expression.Parameter(typeof(object), "values");
            var symbols = schema.Bind(RuleParsingConfig, rule, values);
            // Parse with one implicit fact so bare properties and nested lambdas keep their scope.
            var lambda = (Expression<Func<T, TR>>)DynamicExpressionParser.ParseLambda(
               typeof(Func<T, TR>), RuleParsingConfig, new[] {parameter}, typeof(TR), rule, symbols);
            if (schema.IsEmpty)
               return lambda.Compile();
            return Expression.Lambda<Func<T, object?, TR>>(lambda.Body, parameter, values).Compile();
         });
      }

      private sealed class Entry
      {
         public (string Rule, Type Signature, ParameterSchema Schema) Key { get; }
         public Lazy<Delegate> Function { get; }

         public Entry((string Rule, Type Signature, ParameterSchema Schema) key, Func<Delegate> compile)
         {
            Key = key;
            Function = new Lazy<Delegate>(compile);
         }
      }
   }
}
