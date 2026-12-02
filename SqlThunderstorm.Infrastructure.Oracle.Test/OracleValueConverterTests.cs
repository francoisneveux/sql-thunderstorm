using Oracle.ManagedDataAccess.Types;
using SqlThunderstorm.Infrastructure.Oracle.Service;

namespace SqlThunderstorm.Infrastructure.Oracle.Test
{
    public class OracleValueConverterTests
    {
        [Fact]
        public void Convert_Scalars_PassThrough()
        {
            DateTime date = new DateTime(2026, 11, 24, 10, 0, 0);
            DateTimeOffset offsetDate = new DateTimeOffset(date, TimeSpan.FromHours(2));

            Assert.Null(OracleValueConverter.Convert(DBNull.Value));
            Assert.Equal("abc", OracleValueConverter.Convert("abc"));
            Assert.Equal(19.99m, OracleValueConverter.Convert(19.99m));
            Assert.Equal(42L, OracleValueConverter.Convert(42L));
            Assert.Equal(1.5d, OracleValueConverter.Convert(1.5d));
            Assert.Equal(true, OracleValueConverter.Convert(true));
            Assert.Equal(date, OracleValueConverter.Convert(date));
            Assert.Equal(offsetDate, OracleValueConverter.Convert(offsetDate));
            Assert.Equal(TimeSpan.FromDays(-3), OracleValueConverter.Convert(TimeSpan.FromDays(-3)));
        }

        [Fact]
        public void Convert_Bytes_BecomeHexLikeOracle()
        {
            Assert.Equal("01FF", OracleValueConverter.Convert(new byte[] { 0x01, 0xFF }));
        }

        [Fact]
        public void Convert_NonFiniteFloatingPoint_BecomesText()
        {
            Assert.Equal("NaN", OracleValueConverter.Convert(double.NaN));
            Assert.Equal("Infinity", OracleValueConverter.Convert(float.PositiveInfinity));
            Assert.Equal("-Infinity", OracleValueConverter.Convert(double.NegativeInfinity));
        }

        [Fact]
        public void Convert_Vector_BecomesJsonArray()
        {
            Assert.Equal("[1.5,-2,\"NaN\"]", OracleValueConverter.Convert(new[] { 1.5f, -2f, float.NaN }));
            Assert.Equal("[1,-2]", OracleValueConverter.Convert(new sbyte[] { 1, -2 }));
        }

        [Fact]
        public void Convert_OracleTypes_BecomeTheirText()
        {
            Assert.Equal("0.3333333333333333333333333333333333333333",
                OracleValueConverter.Convert(OracleDecimal.Divide(new OracleDecimal(1), new OracleDecimal(3))));
            Assert.Null(OracleValueConverter.Convert(OracleDecimal.Null));
        }
    }
}
