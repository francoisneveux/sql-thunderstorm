using SqlThunderstorm.Infrastructure.Oracle.Service;

namespace SqlThunderstorm.Infrastructure.Oracle.Test
{
    public class OracleScriptSplitterTests
    {
        [Fact]
        public void Split_SqlStatements_EndAtSemicolonWhichIsRemoved()
        {
            IReadOnlyList<string> statements = OracleScriptSplitter.Split("SELECT 1 FROM dual;\nSELECT 2 FROM dual ;  \n");

            Assert.Equal(["SELECT 1 FROM dual", "SELECT 2 FROM dual"], statements);
        }

        [Fact]
        public void Split_LastStatementWithoutSemicolon_IsKept()
        {
            Assert.Equal(["SELECT 1 FROM dual", "SELECT 2 FROM dual"], OracleScriptSplitter.Split("SELECT 1 FROM dual; SELECT 2 FROM dual"));
        }

        [Fact]
        public void Split_SemicolonsInStringsIdentifiersAndComments_AreIgnored()
        {
            IReadOnlyList<string> statements = OracleScriptSplitter.Split(
                "SELECT 'a;b', 'it''s;', \"x;y\" FROM dual -- c;d\n; /* e;f */ SELECT q'[g;h]' , nq'{i;'j}', Q'!k;!' FROM dual");

            Assert.Equal(2, statements.Count);
            Assert.Equal("SELECT 'a;b', 'it''s;', \"x;y\" FROM dual -- c;d", statements[0]);
            Assert.Equal("/* e;f */ SELECT q'[g;h]' , nq'{i;'j}', Q'!k;!' FROM dual", statements[1]);
        }

        [Fact]
        public void Split_AnonymousBlock_KeepsItsSemicolonsUntilSlash()
        {
            const string block = "DECLARE\n  n NUMBER;\nBEGIN\n  n := 1;\n  DBMS_OUTPUT.PUT_LINE(n);\nEND;";

            IReadOnlyList<string> statements = OracleScriptSplitter.Split($"{block}\n/\nSELECT 1 FROM dual;");

            Assert.Equal([block, "SELECT 1 FROM dual"], statements);
        }

        [Fact]
        public void Split_BlockAtEndOfScript_DoesNotNeedSlash()
        {
            Assert.Equal(["BEGIN NULL; END;"], OracleScriptSplitter.Split("BEGIN NULL; END;"));
        }

        [Fact]
        public void Split_CreateOrReplaceProcedure_IsPlSql()
        {
            const string procedure = "CREATE OR REPLACE EDITIONABLE PROCEDURE p AS\nBEGIN\n  NULL;\nEND;";

            IReadOnlyList<string> statements = OracleScriptSplitter.Split($"-- header\n{procedure}\n/\nCREATE TABLE t (a NUMBER);\n");

            Assert.Equal([$"-- header\n{procedure}", "CREATE TABLE t (a NUMBER)"], statements);
        }

        [Fact]
        public void Split_SlashAloneOnItsLine_EndsSqlStatementToo()
        {
            Assert.Equal(["SELECT 1 FROM dual", "SELECT 2 FROM dual"], OracleScriptSplitter.Split("SELECT 1 FROM dual\n  /  \nSELECT 2 FROM dual\n/\n"));
        }

        [Fact]
        public void Split_SlashInsideALine_IsDivision()
        {
            Assert.Equal(["SELECT 4\n / 2 AS r FROM dual"], OracleScriptSplitter.Split("SELECT 4\n / 2 AS r FROM dual;"));
        }

        [Fact]
        public void Split_SlashAfterSemicolon_DoesNotAddAStatement()
        {
            Assert.Equal(["SELECT 1 FROM dual"], OracleScriptSplitter.Split("SELECT 1 FROM dual;\n/\n"));
        }

        [Fact]
        public void Split_EmptyAndCommentOnlyStatements_AreDropped()
        {
            Assert.Empty(OracleScriptSplitter.Split(" ; -- nothing\n; /* still nothing */ ;\n/\n"));
        }

        [Theory]
        [InlineData("BEGIN", true)]
        [InlineData("DECLARE", true)]
        [InlineData("CREATE FUNCTION", true)]
        [InlineData("CREATE OR REPLACE PACKAGE BODY", true)]
        [InlineData("CREATE OR REPLACE NONEDITIONABLE TRIGGER", true)]
        [InlineData("CREATE TYPE", true)]
        [InlineData("WITH FUNCTION", true)]
        [InlineData("CREATE TABLE", false)]
        [InlineData("CREATE OR REPLACE VIEW", false)]
        [InlineData("WITH cte", false)]
        [InlineData("SELECT", false)]
        [InlineData("-- header\ncreate /* x */ or replace\n  procedure p", true)]
        [InlineData("BEGIN_DATE", false)]
        [InlineData("CREATE TYPE$X", false)]
        public void IsPlSql_RecognizesPlSqlStatements(string leadingWords, bool expected)
        {
            Assert.Equal(expected, OracleScriptSplitter.IsPlSql(leadingWords));
        }

        [Fact]
        public void Split_QInsideAWord_IsNotAlternativeQuoting()
        {
            Assert.Equal(["SELECT irq'a;' FROM dual", "SELECT 2 FROM dual"], OracleScriptSplitter.Split("SELECT irq'a;' FROM dual; SELECT 2 FROM dual"));
        }
    }
}
