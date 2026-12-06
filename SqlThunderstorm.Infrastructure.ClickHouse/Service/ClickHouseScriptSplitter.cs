using System.Text.RegularExpressions;

namespace SqlThunderstorm.Infrastructure.ClickHouse.Service
{
    /// <summary>
    /// Splits a script into statements on <c>;</c>, because ClickHouse runs one statement per query.
    /// Semicolons inside string literals ('...'), quoted identifiers ("..." and `...`) and comments
    /// (<c>--</c>, <c>#</c>, <c>/* */</c>) are ignored; statements made only of comments or blanks are dropped.
    /// </summary>
    public static partial class ClickHouseScriptSplitter
    {
        public static IReadOnlyList<string> Split(string script)
        {
            List<string> statements = [];
            int start = 0;

            foreach (Match separator in Tokens().Matches(script).Where(token => token.Groups["separator"].Success))
            {
                AddStatement(statements, script[start..separator.Index]);
                start = separator.Index + separator.Length;
            }

            AddStatement(statements, script[start..]);

            return statements;
        }

        private static void AddStatement(List<string> statements, string statement)
        {
            string code = Tokens().Replace(statement, token => token.Groups["comment"].Success ? " " : token.Value);

            if (!string.IsNullOrWhiteSpace(code))
            {
                statements.Add(statement.Trim());
            }
        }

        /// <summary>
        /// The tokens that can hold a <c>;</c> (matched whole, so their content is skipped) and the separator itself.
        /// An unterminated string or comment runs to the end of the script.
        /// </summary>
        [GeneratedRegex("""
              '(?: \\. | '' | [^'\\] )*'?          # string: backslash escape or doubled quote
            | "(?: \\. | "" | [^"\\] )*"?          # quoted identifier
            | `(?: \\. | `` | [^`\\] )*`?          # quoted identifier
            | (?<comment> --[^\n]* | \#[^\n]* | /\*.*?(?:\*/|\z) )
            | (?<separator> ; )
            """, RegexOptions.IgnorePatternWhitespace | RegexOptions.Singleline)]
        private static partial Regex Tokens();
    }
}
