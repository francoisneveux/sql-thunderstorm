using System.Text.RegularExpressions;

namespace SqlThunderstorm.Infrastructure.Oracle.Service
{
    /// <summary>
    /// What a SQL Thunderstorm "database" names on an Oracle server: <c>SERVICE</c> (a service name, usually a pluggable
    /// database such as <c>FREEPDB1</c>) or <c>SERVICE/SCHEMA</c> to also make <c>SCHEMA</c> the session's current
    /// schema (<c>ALTER SESSION SET CURRENT_SCHEMA</c>), for one-schema-per-tenant databases.
    /// </summary>
    public sealed partial class OracleTarget
    {
        public required string ServiceName { get; init; }

        public required string? Schema { get; init; }

        public static OracleTarget Parse(string databaseName)
        {
            string[] parts = databaseName.Split('/', 2, StringSplitOptions.TrimEntries);
            OracleTarget target = new OracleTarget
            {
                ServiceName = parts[0],
                Schema = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null
            };

            return target;
        }

        /// <summary>The database name that <see cref="Parse"/> reads back: <c>SERVICE/SCHEMA</c>.</summary>
        public static string Format(string serviceName, string schema)
        {
            return $"{serviceName}/{schema}";
        }

        /// <summary>
        /// The schema as an identifier: a plain name stays unquoted (Oracle folds it to upper case, like in SQL),
        /// anything else is double-quoted (exact case, quotes doubled).
        /// </summary>
        public static string QuoteIdentifier(string name)
        {
            string identifier = PlainIdentifier().IsMatch(name) ? name : $"\"{name.Replace("\"", "\"\"")}\"";

            return identifier;
        }

        [GeneratedRegex("^[A-Za-z][A-Za-z0-9_$#]*$")]
        private static partial Regex PlainIdentifier();
    }
}
