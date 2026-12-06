using Oracle.ManagedDataAccess.Types;
using System.Collections;
using System.Globalization;
using System.Text.Json;

namespace SqlThunderstorm.Infrastructure.Oracle.Service
{
    /// <summary>
    /// Converts a value read by ODP.NET into one the rest of the application (SignalR, history JSON, CSV/JSON/XLSX
    /// exports) already handles: scalar .NET types pass through, RAW/BLOB become hex like Oracle prints them
    /// (<c>01FF</c>), BINARY_FLOAT/DOUBLE NaN and infinities become text (JSON has none), VECTOR becomes a JSON
    /// array and ODP.NET-specific types (<c>OracleDecimal</c>, intervals…) their Oracle text.
    /// </summary>
    public static class OracleValueConverter
    {
        public static object? Convert(object? value)
        {
            object? result = value switch
            {
                null or DBNull => null,
                INullable nullable when nullable.IsNull => null,
                string or bool or char or Guid or TimeSpan or DateOnly or TimeOnly => value,
                sbyte or byte or short or ushort or int or uint or long or ulong or decimal => value,
                float number => float.IsFinite(number) ? number : number.ToString(CultureInfo.InvariantCulture),
                double number => double.IsFinite(number) ? number : number.ToString(CultureInfo.InvariantCulture),
                DateTime or DateTimeOffset => value,
                // Exact type check: the CLR also lets an sbyte[] (an INT8 vector) match "is byte[]"
                byte[] bytes when value.GetType() == typeof(byte[]) => System.Convert.ToHexString(bytes),
                // VECTOR columns (23ai) come back as float[], double[] or sbyte[]
                Array array => JsonSerializer.Serialize(ToJsonArray(array)),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };

            return result;
        }

        /// <summary>Elements of a vector, NaN and infinities as text since JSON has none.</summary>
        private static List<object?> ToJsonArray(IEnumerable array)
        {
            List<object?> elements = [];
            foreach (object? element in array)
            {
                elements.Add(Convert(element));
            }

            return elements;
        }
    }
}
