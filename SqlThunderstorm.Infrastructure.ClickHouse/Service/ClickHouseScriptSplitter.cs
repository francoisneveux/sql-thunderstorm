using System.Text;

namespace SqlThunderstorm.Infrastructure.ClickHouse.Service
{
    /// <summary>
    /// Splits a script into statements on <c>;</c>, because ClickHouse runs one statement per query.
    /// Semicolons inside string literals ('...'), quoted identifiers ("..." and `...`) and comments
    /// (<c>--</c>, <c>#</c>, <c>/* */</c>) are ignored; statements made only of comments or blanks are dropped.
    /// </summary>
    public static class ClickHouseScriptSplitter
    {
        public static IReadOnlyList<string> Split(string script)
        {
            List<string> statements = [];
            StringBuilder current = new();
            bool hasCode = false;
            int i = 0;

            while (i < script.Length)
            {
                char c = script[i];
                char next = i + 1 < script.Length ? script[i + 1] : '\0';

                if (c == '\'' || c == '"' || c == '`')
                {
                    int end = SkipQuoted(script, i, c);
                    current.Append(script, i, end - i);
                    hasCode = true;
                    i = end;
                }
                else if ((c == '-' && next == '-') || c == '#')
                {
                    int end = script.IndexOf('\n', i);
                    end = end < 0 ? script.Length : end;
                    current.Append(script, i, end - i);
                    i = end;
                }
                else if (c == '/' && next == '*')
                {
                    int end = script.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    end = end < 0 ? script.Length : end + 2;
                    current.Append(script, i, end - i);
                    i = end;
                }
                else if (c == ';')
                {
                    AddStatement(statements, current, hasCode);
                    current.Clear();
                    hasCode = false;
                    i++;
                }
                else
                {
                    current.Append(c);
                    hasCode |= !char.IsWhiteSpace(c);
                    i++;
                }
            }

            AddStatement(statements, current, hasCode);

            return statements;
        }

        /// <summary>Returns the index just after the closing quote (backslash escapes and doubled quotes).</summary>
        private static int SkipQuoted(string script, int start, char quote)
        {
            int i = start + 1;
            bool closed = false;

            while (i < script.Length && !closed)
            {
                if (script[i] == '\\')
                {
                    i += 2;
                }
                else if (script[i] == quote && i + 1 < script.Length && script[i + 1] == quote)
                {
                    i += 2;
                }
                else if (script[i] == quote)
                {
                    closed = true;
                    i++;
                }
                else
                {
                    i++;
                }
            }

            return Math.Min(i, script.Length);
        }

        private static void AddStatement(List<string> statements, StringBuilder current, bool hasCode)
        {
            if (hasCode)
            {
                statements.Add(current.ToString().Trim());
            }
        }
    }
}
