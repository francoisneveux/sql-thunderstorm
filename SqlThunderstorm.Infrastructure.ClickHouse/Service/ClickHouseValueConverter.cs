using System.Collections;
using System.Globalization;
using System.Net;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SqlThunderstorm.Infrastructure.ClickHouse.Service
{
    /// <summary>
    /// Converts a ClickHouse value into one the rest of the application (SignalR, history JSON, CSV/JSON/XLSX
    /// exports) already handles: scalar .NET types pass through, big integers and IP addresses become text,
    /// and Array/Tuple/Map/Nested become a JSON string (Array(UInt8) included: the driver reads it as byte[],
    /// which would otherwise be serialized as base64).
    /// </summary>
    public static class ClickHouseValueConverter
    {
        public static object? Convert(object? value)
        {
            object? result = value switch
            {
                null or DBNull => null,
                string or bool or char or Guid or TimeSpan or DateOnly or TimeOnly => value,
                sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal => value,
                DateTime or DateTimeOffset => value,
                BigInteger or Int128 or UInt128 => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
                IPAddress address => address.ToString(),
                JsonNode node => node.ToJsonString(),
                IDictionary or IEnumerable or ITuple => JsonSerializer.Serialize(ToJsonTree(value)),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };

            return result;
        }

        /// <summary>Same as <see cref="Convert"/>, but nested collections stay structured so they serialize as JSON.</summary>
        private static object? ToJsonTree(object? value)
        {
            object? result;

            if (value is JsonNode node)
            {
                result = node.DeepClone();
            }
            else if (value is IDictionary dictionary)
            {
                Dictionary<string, object?> map = [];
                foreach (DictionaryEntry entry in dictionary)
                {
                    map[System.Convert.ToString(Convert(entry.Key), CultureInfo.InvariantCulture) ?? ""] = ToJsonTree(entry.Value);
                }
                result = map;
            }
            else if (value is ITuple tuple)
            {
                List<object?> items = [];
                for (int i = 0; i < tuple.Length; i++)
                {
                    items.Add(ToJsonTree(tuple[i]));
                }
                result = items;
            }
            else if (value is IEnumerable enumerable and not string)
            {
                List<object?> items = [];
                foreach (object? item in enumerable)
                {
                    items.Add(ToJsonTree(item));
                }
                result = items;
            }
            else
            {
                result = Convert(value);
            }

            return result;
        }
    }
}
