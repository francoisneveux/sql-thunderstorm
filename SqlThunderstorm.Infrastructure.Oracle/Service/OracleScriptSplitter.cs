using System.Text.RegularExpressions;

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
    public static partial class OracleScriptSplitter
    {
        public static IReadOnlyList<string> Split(string script)
        {
            List<string> statements = [];
            int start = 0;
            bool? plSql = null; // known at the first ';' of the current statement

            foreach (Match token in Tokens().Matches(script))
            {
                bool semicolon = token.Groups["semicolon"].Success;

                if (semicolon)
                {
                    plSql ??= IsPlSql(script[start..token.Index]);
                }

                if (token.Groups["slash"].Success || (semicolon && plSql == false))
                {
                    AddStatement(statements, script[start..token.Index]);
                    start = token.Index + token.Length;
                    plSql = null;
                }
            }

            AddStatement(statements, script[start..]);

            return statements;
        }

        /// <summary>Whether a statement starting with this text is a PL/SQL block, whose semicolons do not end it.</summary>
        public static bool IsPlSql(string statement) => PlSqlStart().IsMatch(WithoutComments(statement));

        private static void AddStatement(List<string> statements, string statement)
        {
            if (!string.IsNullOrWhiteSpace(WithoutComments(statement)))
            {
                statements.Add(statement.Trim());
            }
        }

        private static string WithoutComments(string text) =>
            Tokens().Replace(text, token => token.Groups["comment"].Success ? " " : token.Value);

        /// <summary>
        /// The tokens that can hold a <c>;</c> or a <c>/</c> (matched whole, so their content is skipped) and the
        /// separators themselves. An unterminated string or comment runs to the end of the script.
        /// </summary>
        [GeneratedRegex("""
              (?<slash> ^[^\S\n]*/[^\S\n]*$ )                    # "/" alone on its line
            | (?<comment> --[^\n]* | /\*.*?(?:\*/|\z) )
            | (?<![\w$\#]) [nN]?[qQ]'                            # alternative quoting: q'[…]', nq'{…}', q'!…!'
              (?: \[.*?(?:\]'|\z) | \{.*?(?:\}'|\z) | <.*?(?:>'|\z) | \(.*?(?:\)'|\z) | (?<delimiter>.).*?(?:\k<delimiter>'|\z) )
            | '(?: '' | [^'] )*'?                                # string: doubled quote
            | "(?: "" | [^"] )*"?                                # quoted identifier
            | (?<semicolon> ; )
            """, RegexOptions.IgnorePatternWhitespace | RegexOptions.Singleline | RegexOptions.Multiline)]
        private static partial Regex Tokens();

        /// <summary>The leading words of a PL/SQL statement (CREATE modifiers up to <c>CREATE OR REPLACE NONEDITIONABLE AND COMPILE JAVA</c>).</summary>
        [GeneratedRegex("""
            ^\s*
            (?: BEGIN | DECLARE
              | WITH \s+ (?:FUNCTION|PROCEDURE)
              | CREATE (?: \s+ (?:OR|REPLACE|EDITIONABLE|NONEDITIONABLE|EDITIONING|AND|COMPILE|RESOLVE|NOFORCE|FORCE) )*
                \s+ (?:FUNCTION|PROCEDURE|PACKAGE|TRIGGER|TYPE|LIBRARY|JAVA) )
            (?![\w$\#])
            """, RegexOptions.IgnorePatternWhitespace | RegexOptions.IgnoreCase)]
        private static partial Regex PlSqlStart();
    }
}
