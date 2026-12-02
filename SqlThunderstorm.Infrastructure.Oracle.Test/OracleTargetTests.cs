using SqlThunderstorm.Infrastructure.Oracle.Service;

namespace SqlThunderstorm.Infrastructure.Oracle.Test
{
    public class OracleTargetTests
    {
        [Theory]
        [InlineData("FREEPDB1", "FREEPDB1", null)]
        [InlineData("FREEPDB1/DBORDERS_ONE", "FREEPDB1", "DBORDERS_ONE")]
        [InlineData(" orclpdb / hr ", "orclpdb", "hr")]
        [InlineData("FREEPDB1/", "FREEPDB1", null)]
        public void Parse_SplitsServiceAndSchema(string databaseName, string serviceName, string? schema)
        {
            OracleTarget target = OracleTarget.Parse(databaseName);

            Assert.Equal(serviceName, target.ServiceName);
            Assert.Equal(schema, target.Schema);
        }

        [Theory]
        [InlineData("DbOrders_One", "DbOrders_One")]
        [InlineData("HR$X#1", "HR$X#1")]
        [InlineData("my schema", "\"my schema\"")]
        [InlineData("a\"b", "\"a\"\"b\"")]
        [InlineData("1abc", "\"1abc\"")]
        public void QuoteIdentifier_QuotesOnlyWhatIsNotAPlainName(string name, string expected)
        {
            Assert.Equal(expected, OracleTarget.QuoteIdentifier(name));
        }

        [Fact]
        public void Format_IsReadBackByParse()
        {
            OracleTarget target = OracleTarget.Parse(OracleTarget.Format("FREEPDB1", "DBORDERS_ONE"));

            Assert.Equal("FREEPDB1", target.ServiceName);
            Assert.Equal("DBORDERS_ONE", target.Schema);
        }

    }
}
