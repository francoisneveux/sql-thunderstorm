using SqlThunderstorm.Infrastructure.ClickHouse.Service;

namespace SqlThunderstorm.Infrastructure.ClickHouse.Test
{
    public class ClickHouseScriptSplitterTests
    {
        [Fact]
        public void Split_SingleStatementWithoutSemicolon_ReturnsIt()
        {
            IReadOnlyList<string> statements = ClickHouseScriptSplitter.Split("SELECT 1");

            Assert.Equal(["SELECT 1"], statements);
        }

        [Fact]
        public void Split_SeveralStatements_ReturnsEachTrimmed()
        {
            IReadOnlyList<string> statements = ClickHouseScriptSplitter.Split("SELECT 1;\n  SELECT 2 ;\nSELECT 3;");

            Assert.Equal(["SELECT 1", "SELECT 2", "SELECT 3"], statements);
        }

        [Fact]
        public void Split_IgnoresSemicolonsInStringsAndQuotedIdentifiers()
        {
            IReadOnlyList<string> statements = ClickHouseScriptSplitter.Split(
                "SELECT 'a;b', 'it''s;', 'x\\';y' AS \"c;d\", 1 AS `e;f`; SELECT 2");

            Assert.Equal(["SELECT 'a;b', 'it''s;', 'x\\';y' AS \"c;d\", 1 AS `e;f`", "SELECT 2"], statements);
        }

        [Fact]
        public void Split_IgnoresSemicolonsInComments()
        {
            IReadOnlyList<string> statements = ClickHouseScriptSplitter.Split(
                "-- first; still a comment\nSELECT 1 /* inline; comment */;\n# hash; comment\nSELECT 2");

            Assert.Equal(2, statements.Count);
            Assert.EndsWith("SELECT 1 /* inline; comment */", statements[0]);
            Assert.EndsWith("SELECT 2", statements[1]);
        }

        [Fact]
        public void Split_DropsEmptyAndCommentOnlyStatements()
        {
            IReadOnlyList<string> statements = ClickHouseScriptSplitter.Split(";;  \n SELECT 1; -- trailing comment\n ; /* only */ ;");

            Assert.Equal(["SELECT 1"], statements);
        }

        [Fact]
        public void Split_UnterminatedStringKeepsTheRestOfTheScript()
        {
            IReadOnlyList<string> statements = ClickHouseScriptSplitter.Split("SELECT 'abc; SELECT 2");

            Assert.Equal(["SELECT 'abc; SELECT 2"], statements);
        }
    }
}
