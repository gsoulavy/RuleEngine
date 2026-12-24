using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Dynamic.Core.Exceptions;
using System.Linq.Dynamic.Core.Tokenizer;
using System.Linq.Expressions;
using System.Reflection;

namespace GSoulavy.RuleEngine
{
   /// <summary>Only the schema is cached. The values belong to a single call or bound delegate.</summary>
   internal readonly struct RuleParameters
   {
      public ParameterSchema Schema { get; }
      public object? Values { get; }

      public RuleParameters(object? parameters)
      {
         if (parameters is IDictionary<string, object?> || parameters is IReadOnlyDictionary<string, object?>)
         {
            var entries = ((IEnumerable<KeyValuePair<string, object?>>)parameters)
               .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).ToArray();
            Schema = new ParameterSchema(entries);
            Values = entries.Select(entry => entry.Value).ToArray();
         }
         else
         {
            Schema = new ParameterSchema(parameters?.GetType());
            Values = parameters;
         }
      }
   }

   internal readonly struct ParameterSchema : IEquatable<ParameterSchema>
   {
      private readonly Type? _objectType;
      private readonly (string Name, Type Type)[]? _slots;
      public bool IsEmpty => _objectType == null && _slots == null;

      public ParameterSchema(Type? objectType)
      {
         _objectType = objectType;
         _slots = null;
      }

      public ParameterSchema(KeyValuePair<string, object?>[] entries)
      {
         _objectType = null;
         _slots = new (string, Type)[entries.Length];
         for (var i = 0; i < entries.Length; i++)
         {
            var name = entries[i].Key;
            if (string.IsNullOrWhiteSpace(name) ||
                (i > 0 && StringComparer.OrdinalIgnoreCase.Equals(name, entries[i - 1].Key)))
               throw new ArgumentException("Parameter names must be nonblank and unique ignoring case.", "parameters");

            _slots[i] = (name, entries[i].Value?.GetType() ?? typeof(object));
         }
      }

      public bool Equals(ParameterSchema other)
      {
         if (_objectType != other._objectType || _slots?.Length != other._slots?.Length)
            return false;
         if (_slots == null || other._slots == null)
            return true;
         for (var i = 0; i < _slots.Length; i++)
         {
            if (_slots[i].Type != other._slots[i].Type ||
                !StringComparer.OrdinalIgnoreCase.Equals(_slots[i].Name, other._slots[i].Name))
               return false;
         }
         return true;
      }

      public override bool Equals(object? obj) => obj is ParameterSchema other && Equals(other);

      public override int GetHashCode()
      {
         if (_slots == null)
            return _objectType?.GetHashCode() ?? 0;
         var hash = 17;
         foreach (var slot in _slots)
            hash = unchecked(hash * 31 + StringComparer.OrdinalIgnoreCase.GetHashCode(slot.Name) ^ slot.Type.GetHashCode());
         return hash;
      }

      // Dynamic LINQ also accepts @Name as an escaped property. Check tokens before parsing
      // so a missing parameter never silently binds to a fact. Leave literals and f.@Name alone.
      public Dictionary<string, object> Bind(ParsingConfig config, string rule, ParameterExpression values)
      {
         var symbols = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
         if (_slots != null)
         {
            var array = Expression.Convert(values, typeof(object[]));
            for (var i = 0; i < _slots.Length; i++)
            {
               var item = Expression.ArrayIndex(array, Expression.Constant(i));
               symbols.Add("@" + _slots[i].Name, Expression.Convert(item, _slots[i].Type));
            }
         }
         else if (_objectType != null)
         {
            var instance = Expression.Convert(values, _objectType);
            foreach (var property in _objectType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
               if (property.GetGetMethod() == null || property.GetIndexParameters().Length != 0)
                  continue;
               if (symbols.ContainsKey("@" + property.Name))
                  throw new ArgumentException("Parameter names must be unique ignoring case.", "parameters");
               symbols.Add("@" + property.Name, Expression.Property(instance, property));
            }
         }

         if (rule.IndexOf('@') >= 0)
         {
            var parser = new TextParser(config, rule);
            var previous = TokenId.Unknown;
            while (parser.CurrentToken.Id != TokenId.End)
            {
               var token = parser.CurrentToken;
               if (previous != TokenId.Dot && token.Id == TokenId.Identifier &&
                   token.Text.StartsWith("@", StringComparison.Ordinal) && !symbols.ContainsKey(token.Text))
                  throw new ParseException($"Missing rule parameter '{token.Text}'.", token.Pos);
               previous = token.Id;
               parser.NextToken();
            }
         }
         return symbols;
      }
   }
}
