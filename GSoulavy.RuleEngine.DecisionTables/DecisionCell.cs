using System;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace GSoulavy.RuleEngine.DecisionTables
{
   /// <summary>Direct public properties only. Each column has one compiled accessor per builder.</summary>
   public sealed class DecisionColumn<TInput>
   {
      public string Name { get; }
      public string Type { get; }
      public bool AllowsNull { get; }
      internal Func<TInput, object?> Read { get; }

      internal DecisionColumn(string name)
      {
         var properties = typeof(TInput).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
               && p.GetGetMethod() != null && p.GetIndexParameters().Length == 0).ToArray();
         if (properties.Length != 1)
            throw new ArgumentException($"Expected one readable property '{name}' on {typeof(TInput).Name}.");
         var property = properties[0];
         Name = property.Name;
         var nullable = Nullable.GetUnderlyingType(property.PropertyType);
         var type = nullable ?? property.PropertyType;
         AllowsNull = nullable != null || !type.IsValueType;
         Type = type == typeof(string) ? "string" : type == typeof(int) ? "int" :
            type == typeof(long) ? "long" : type == typeof(decimal) ? "decimal" :
            type == typeof(bool) ? "bool" : throw new ArgumentException($"Unsupported column type for '{name}'.");
         var input = Expression.Parameter(typeof(TInput), "input");
         Read = Expression.Lambda<Func<TInput, object?>>(
            Expression.Convert(Expression.Property(input, property), typeof(object)), input).Compile();
      }
   }

   public sealed class DecisionCell<TInput>
   {
      public DecisionColumn<TInput> Column { get; }
      public string? Condition { get; }
      internal object? Operand { get; }
      private readonly string _operator = "=";

      internal DecisionCell(DecisionColumn<TInput> column, string? condition)
      {
         Column = column;
         Condition = condition;
         if (condition == null)
         {
            if (!column.AllowsNull)
               throw new ArgumentException($"Column '{column.Name}' cannot be null.");
            return;
         }

         if (column.Type == "string")
         {
            Operand = condition;
            return;
         }

         var value = condition.Trim();
         if (column.Type == "bool")
         {
            if (!bool.TryParse(value, out var flag))
               throw new ArgumentException($"Expected true or false in '{column.Name}'.");
            Operand = flag;
            return;
         }

         foreach (var op in new[] {"<=", ">=", "!=", "==", "=", "<", ">"})
         {
            if (value.StartsWith(op, StringComparison.Ordinal))
            {
               _operator = op;
               value = value.Substring(op.Length).TrimStart();
               break;
            }
         }
         const NumberStyles number = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
         if (value.IndexOf('\0') >= 0 || !decimal.TryParse(value, number, CultureInfo.InvariantCulture, out var threshold) ||
            WouldRound(value, threshold) ||
            (column.Type != "decimal" && decimal.Truncate(threshold) != threshold) ||
            (column.Type == "int" && (threshold < int.MinValue || threshold > int.MaxValue)) ||
            (column.Type == "long" && (threshold < long.MinValue || threshold > long.MaxValue)))
            throw new ArgumentException($"Invalid {column.Type} comparison in column '{column.Name}'.");
         Operand = threshold;
      }

      // Decimal.TryParse may silently round a boundary. Reject any discarded nonzero fraction.
      private static bool WouldRound(string value, decimal threshold)
      {
         var point = value.IndexOf('.');
         if (point < 0)
            return false;
         var scale = (decimal.GetBits(threshold)[3] >> 16) & 255;
         return value.TrimEnd('0').Length - point - 1 > scale;
      }

      internal bool Matches(object? value)
      {
         if (Operand == null || value == null)
            return Operand == null && value == null;
         if (!(Operand is decimal threshold))
            return Operand.Equals(value);

         var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
         return _operator switch
         {
            ">" => number > threshold,
            ">=" => number >= threshold,
            "<" => number < threshold,
            "<=" => number <= threshold,
            "!=" => number != threshold,
            _ => number == threshold
         };
      }
   }
}
