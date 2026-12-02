using System.Buffers.Binary;
using System.Collections;
using System.Globalization;
using System.Net;
using System.Numerics;
using System.Text;
using System.Text.Json;
using NpgsqlTypes;

namespace SqlThunderstorm.Infrastructure.PostgreSql.Service
{
    /// <summary>
    /// Converts a value read by Npgsql into one the rest of the application (SignalR, history JSON,
    /// CSV/JSON/XLSX exports) already handles: scalar .NET types pass through, network and geometric types
    /// become their PostgreSQL text, <c>bytea</c> becomes <c>\x…</c> hex, bit strings become <c>0101</c>,
    /// and arrays / <c>hstore</c> / records become a JSON string.
    /// </summary>
    public static class PostgreSqlValueConverter
    {
        public static object? Convert(object? value)
        {
            object? result = value switch
            {
                null or DBNull => null,
                string or bool or char or Guid or TimeSpan or DateOnly or TimeOnly => value,
                // JSON (SignalR, history) has no NaN/Infinity: keep their PostgreSQL text
                double number when !double.IsFinite(number) => number.ToString(CultureInfo.InvariantCulture),
                float number when !float.IsFinite(number) => number.ToString(CultureInfo.InvariantCulture),
                sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal => value,
                DateTime or DateTimeOffset => value,
                BigInteger big => big.ToString(CultureInfo.InvariantCulture),
                IPAddress address => address.ToString(),
                byte[] bytes => $"\\x{System.Convert.ToHexStringLower(bytes)}",
                BitArray bits => ToBitString(bits),
                NpgsqlInterval interval => FormatInterval(interval),
                IDictionary or IEnumerable => JsonSerializer.Serialize(ToJsonTree(value)),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };

            return result;
        }

        /// <summary>
        /// PostgreSQL-like text of an interval that does not fit a <see cref="TimeSpan"/> (it has months),
        /// e.g. <c>1 year 2 mons 3 days 04:05:06</c>.
        /// </summary>
        public static string FormatInterval(NpgsqlInterval interval)
        {
            List<string> parts = [];
            int years = interval.Months / 12;
            int months = interval.Months % 12;
            if (years != 0)
            {
                parts.Add($"{years} {(Math.Abs(years) == 1 ? "year" : "years")}");
            }
            if (months != 0)
            {
                parts.Add($"{months} {(Math.Abs(months) == 1 ? "mon" : "mons")}");
            }
            if (interval.Days != 0)
            {
                parts.Add($"{interval.Days} {(Math.Abs(interval.Days) == 1 ? "day" : "days")}");
            }
            if (interval.Time != 0 || parts.Count == 0)
            {
                TimeSpan time = TimeSpan.FromTicks(interval.Time * 10);
                string sign = time < TimeSpan.Zero ? "-" : "";
                parts.Add($"{sign}{time.Duration():hh\\:mm\\:ss}");
            }

            string text = string.Join(' ', parts);

            return text;
        }

        /// <summary>
        /// Exact text of a <c>numeric</c> from its binary wire format (used when it does not fit a decimal):
        /// int16 digit count, int16 weight, int16 sign, int16 display scale, then base-10000 digits.
        /// </summary>
        public static string DecodeNumeric(ReadOnlySpan<byte> data)
        {
            int count = BinaryPrimitives.ReadInt16BigEndian(data);
            int weight = BinaryPrimitives.ReadInt16BigEndian(data[2..]);
            ushort sign = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
            int scale = BinaryPrimitives.ReadInt16BigEndian(data[6..]);

            string text;
            if (sign is 0xC000 or 0xD000 or 0xF000)
            {
                text = sign == 0xC000 ? "NaN" : sign == 0xD000 ? "Infinity" : "-Infinity";
            }
            else
            {
                StringBuilder builder = new StringBuilder();
                if (weight < 0)
                {
                    builder.Append('0');
                }
                for (int i = 0; i <= weight; i++)
                {
                    builder.Append(i == 0 ? NumericDigit(data, count, i).ToString(CultureInfo.InvariantCulture) : NumericDigit(data, count, i).ToString("D4", CultureInfo.InvariantCulture));
                }

                if (scale > 0)
                {
                    StringBuilder fraction = new StringBuilder();
                    for (int i = weight + 1; fraction.Length < scale; i++)
                    {
                        fraction.Append(NumericDigit(data, count, i).ToString("D4", CultureInfo.InvariantCulture));
                    }
                    builder.Append('.').Append(fraction.ToString(0, scale));
                }

                text = sign == 0x4000 ? $"-{builder}" : builder.ToString();
            }

            return text;
        }

        /// <summary>Base-10000 digit <paramref name="index"/> of a binary numeric (0 outside the stored digits).</summary>
        private static int NumericDigit(ReadOnlySpan<byte> data, int count, int index)
        {
            int digit = index >= 0 && index < count ? BinaryPrimitives.ReadInt16BigEndian(data[(8 + (2 * index))..]) : 0;

            return digit;
        }

        private static string ToBitString(BitArray bits)
        {
            StringBuilder builder = new StringBuilder(bits.Length);
            for (int i = 0; i < bits.Length; i++)
            {
                builder.Append(bits[i] ? '1' : '0');
            }

            string text = builder.ToString();

            return text;
        }

        /// <summary>Same as <see cref="Convert"/>, but nested collections stay structured so they serialize as JSON.</summary>
        private static object? ToJsonTree(object? value)
        {
            object? result;

            if (value is IDictionary dictionary)
            {
                Dictionary<string, object?> map = [];
                foreach (DictionaryEntry entry in dictionary)
                {
                    map[System.Convert.ToString(Convert(entry.Key), CultureInfo.InvariantCulture) ?? ""] = ToJsonTree(entry.Value);
                }
                result = map;
            }
            else if (value is IEnumerable enumerable and not string and not byte[] and not BitArray)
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
