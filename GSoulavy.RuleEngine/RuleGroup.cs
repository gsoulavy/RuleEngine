using System;
using System.Collections.Generic;
using System.Linq;

namespace GSoulavy.RuleEngine
{
   public enum RuleOperator
   {
      All,
      Any,
      Not,
      AtLeast
   }

   /// <summary>An immutable condition or composite in a rule tree.</summary>
   public abstract class RuleNode
   {
      private protected RuleNode() { }
   }

   public sealed class RuleCondition : RuleNode
   {
      internal const string PredicateLabel = "[typed predicate]";
      private readonly Delegate? _predicate;
      public RuleInfo Rule { get; }

      public RuleCondition(IRule rule) : this(new RuleInfo(rule, nameof(rule))) { }

      internal RuleCondition(RuleInfo rule)
      {
         Rule = rule;
      }

      internal RuleCondition(IRule rule, Delegate? predicate) : this(rule)
      {
         _predicate = predicate;
      }

      internal Func<T, bool>? GetPredicate<T>()
      {
         if (_predicate == null)
            return null;
         return _predicate as Func<T, bool>
            ?? throw new ArgumentException($"The predicate cannot accept facts of type {typeof(T)}.");
      }
   }

   /// <summary>Logical operators count direct children. A nested group contributes one decision.</summary>
   public sealed class RuleGroup : RuleNode
   {
      public RuleOperator Operator { get; }
      public int? Minimum { get; }
      public IReadOnlyList<RuleNode> Children { get; }

      private RuleGroup(RuleOperator op, RuleNode[] children, int? minimum = null)
      {
         if (children == null)
            throw new ArgumentNullException(nameof(children));
         if (children.Length == 0 || children.Any(child => child == null))
            throw new ArgumentException("Supply at least one child and no null children.", nameof(children));
         if (minimum.HasValue && (minimum.Value < 1 || minimum.Value > children.Length))
            throw new ArgumentOutOfRangeException(nameof(minimum));

         Operator = op;
         Minimum = minimum;
         Children = Array.AsReadOnly((RuleNode[])children.Clone());
      }

      public static RuleGroup All(params RuleNode[] children) => new RuleGroup(RuleOperator.All, children);
      public static RuleGroup Any(params RuleNode[] children) => new RuleGroup(RuleOperator.Any, children);
      public static RuleGroup Not(RuleNode child) => new RuleGroup(RuleOperator.Not, new[] {child});
      public static RuleGroup AtLeast(int minimum, params RuleNode[] children)
         => new RuleGroup(RuleOperator.AtLeast, children, minimum);

      /// <summary>Copy definitions such as JSON rules into an All group.</summary>
      public static RuleGroup FromRules(IEnumerable<IRule> rules)
      {
         if (rules == null)
            throw new ArgumentNullException(nameof(rules));
         return All(rules.Select(rule => new RuleCondition(rule)).ToArray());
      }

      /// <summary>Capture the matching registrations, including IDs and disabled rules, in an All group.</summary>
      public static RuleGroup FromEngine(IRuleEngine engine, string? key = null)
      {
         if (engine == null)
            throw new ArgumentNullException(nameof(engine));
         return All(engine.GetRules(key).Select(info => new RuleCondition(info)).ToArray());
      }
   }
}
