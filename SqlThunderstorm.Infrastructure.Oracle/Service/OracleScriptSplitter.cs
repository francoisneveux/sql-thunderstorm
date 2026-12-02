using System.Text;

namespace SqlThunderstorm.Infrastructure.Oracle.Service
{
    /// <summary>
    /// Splits a script into statements, because Oracle runs one statement per command. Same rules as SQL*Plus
    /// and SQL Developer:
    /// <list type="bullet">
    /// <item>a SQL statement ends at <c>;</c> (removed: Oracle refuses it) or at a line holding only <c>/</c>;</item>
    /// <item>a PL/SQL block (<c>BEGIN</c>, <c>DECLARE</c>, <c>CREATE [OR REPLACE] PROCEDURE|FUNCTION|PACKAGE|TRIGGER|TYPE…</c>,
    /// <c>WITH FUNCTION</c>) contains semicolons: it ends at a line holding only <c>/</c>, or at the end of the script.</item>
    /// </list>
    /// Semicolons and slashes inside string literals (<c>'…'</c>, <c>q'[…]'</c>), quoted identifiers (<c>"…"</c>) and
    /// comments (<c>--</c>, <c>/* */</c>) are ignored; statements made only of comments or blanks are dropped.
    /// </summary>
    public static class OracleScriptSplitter
    {
        /// <summary>Leading words that make a statement PL/SQL (checked on the first words after CREATE [OR REPLACE] [EDITIONABLE…]).</summary>
        private static readonly HashSet<string> PlSqlObjects = ["FUNCTION", "PROCEDURE", "PACKAGE", "TRIGGER", "TYPE", "LIBRARY", "JAVA"];

        private static readonly HashSet<string> CreateModifiers = ["OR", "REPLACE", "EDITIONABLE", "NONEDITIONABLE", "EDITIONING", "AND", "COMPILE", "RESOLVE", "NOFORCE", "FORCE"];

        /// <summary>Enough leading words to recognize <c>CREATE OR REPLACE NONEDITIONABLE AND COMPILE JAVA</c>.</summary>
        private const int LeadingWordCount = 8;

        public static IReadOnlyList<string> Split(string script)
        {
            List<string> statements = [];
            StringBuilder current = new();
            List<string> words = [];
            bool hasCode = false;
            bool atLineStart = true;
            int i = 0;

            while (i < script.Length)
            {
                char c = script[i];
                char next = i + 1 < script.Length ? script[i + 1] : '\0';
                int end;

                if (IsAlternativeQuote(script, i))
                {
                    end = SkipAlternativeQuote(script, i);
                    current.Append(script, i, end - i);
                    hasCode = true;
                    atLineStart = false;
                    i = end;
                }
                else if (c == '\'' || c == '"')
                {
                    end = SkipQuoted(script, i, c);
                    current.Append(script, i, end - i);
                    hasCode = true;
                    atLineStart = false;
                    i = end;
                }
                else if (c == '-' && next == '-')
                {
                    end = script.IndexOf('\n', i);
                    end = end < 0 ? script.Length : end;
                    current.Append(script, i, end - i);
                    i = end;
                }
                else if (c == '/' && next == '*')
                {
                    end = script.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    end = end < 0 ? script.Length : end + 2;
                    current.Append(script, i, end - i);
                    atLineStart = false;
                    i = end;
                }
                else if (c == '/' && atLineStart && IsRestOfLineBlank(script, i + 1))
                {
                    // "/" alone on its line: runs the buffer (the only way to end a PL/SQL block)
                    AddStatement(statements, current, hasCode);
                    current.Clear();
                    words.Clear();
                    hasCode = false;
                    i++;
                }
                else if (c == ';' && !IsPlSql(words))
                {
                    AddStatement(statements, current, hasCode);
                    current.Clear();
                    words.Clear();
                    hasCode = false;
                    atLineStart = false;
                    i++;
                }
                else if (IsWordStart(c))
                {
                    end = i + 1;
                    while (end < script.Length && IsWordPart(script[end]))
                    {
                        end++;
                    }

                    if (words.Count < LeadingWordCount)
                    {
                        words.Add(script[i..end].ToUpperInvariant());
                    }

                    current.Append(script, i, end - i);
                    hasCode = true;
                    atLineStart = false;
                    i = end;
                }
                else
                {
                    current.Append(c);
                    hasCode |= !char.IsWhiteSpace(c);
                    atLineStart = c == '\n' || (atLineStart && char.IsWhiteSpace(c));
                    i++;
                }
            }

            AddStatement(statements, current, hasCode);

            return statements;
        }

        /// <summary>Whether the statement started by these words is a PL/SQL block, whose semicolons do not end it.</summary>
        public static bool IsPlSql(IReadOnlyList<string> words)
        {
            bool plSql = false;

            if (words.Count > 0 && (words[0] == "BEGIN" || words[0] == "DECLARE"))
            {
                plSql = true;
            }
            else if (words.Count > 1 && words[0] == "WITH" && (words[1] == "FUNCTION" || words[1] == "PROCEDURE"))
            {
                plSql = true;
            }
            else if (words.Count > 0 && words[0] == "CREATE")
            {
                string? objectType = words.Skip(1).SkipWhile(CreateModifiers.Contains).FirstOrDefault();
                plSql = objectType is not null && PlSqlObjects.Contains(objectType);
            }

            return plSql;
        }

        private static bool IsWordStart(char c) => char.IsLetter(c);

        private static bool IsWordPart(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '#';

        /// <summary>q'[…]', Q'{…}', nq'&lt;…&gt;' and q'!…!': Oracle's alternative quoting (no doubled quotes inside).</summary>
        private static bool IsAlternativeQuote(string script, int i)
        {
            int q = i < script.Length && (script[i] == 'n' || script[i] == 'N') ? i + 1 : i;
            bool isQ = q + 2 < script.Length && (script[q] == 'q' || script[q] == 'Q') && script[q + 1] == '\'';
            bool startsWord = i == 0 || !IsWordPart(script[i - 1]);

            return isQ && startsWord;
        }

        /// <summary>Returns the index just after the closing <c>X'</c> of a q-quoted literal starting at <paramref name="start"/> (q or nq).</summary>
        private static int SkipAlternativeQuote(string script, int start)
        {
            int quote = script.IndexOf('\'', start);
            char open = script[quote + 1];
            char close = open switch
            {
                '[' => ']',
                '{' => '}',
                '<' => '>',
                '(' => ')',
                _ => open
            };

            int end = script.IndexOf($"{close}'", quote + 2, StringComparison.Ordinal);
            end = end < 0 ? script.Length : end + 2;

            return end;
        }

        /// <summary>Returns the index just after the closing quote (a doubled quote is an escaped one).</summary>
        private static int SkipQuoted(string script, int start, char quote)
        {
            int i = start + 1;
            bool closed = false;

            while (i < script.Length && !closed)
            {
                if (script[i] == quote && i + 1 < script.Length && script[i + 1] == quote)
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

        private static bool IsRestOfLineBlank(string script, int start)
        {
            int i = start;
            while (i < script.Length && script[i] != '\n' && char.IsWhiteSpace(script[i]))
            {
                i++;
            }

            bool blank = i == script.Length || script[i] == '\n';

            return blank;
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
