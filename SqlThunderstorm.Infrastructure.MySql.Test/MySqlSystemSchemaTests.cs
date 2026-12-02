using SqlThunderstorm.Infrastructure.MySql.Service;

namespace SqlThunderstorm.Infrastructure.MySql.Test
{
    public class MySqlSystemSchemaTests
    {
        [Theory]
        [InlineData("information_schema", true)]
        [InlineData("MySQL", true)]
        [InlineData("performance_schema", true)]
        [InlineData("sys", true)]
        [InlineData("DbInventory_One", false)]
        [InlineData("sys_data", false)]
        public void IsSystemSchema_RecognizesTheSchemasOfMySqlItself(string name, bool expected)
        {
            Assert.Equal(expected, MySqlEngine.IsSystemSchema(name));
        }
    }
}
