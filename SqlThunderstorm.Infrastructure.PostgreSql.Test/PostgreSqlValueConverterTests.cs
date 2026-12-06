using NpgsqlTypes;
using SqlThunderstorm.Infrastructure.PostgreSql.Service;
using System.Collections;
using System.Net;
using System.Numerics;

namespace SqlThunderstorm.Infrastructure.PostgreSql.Test
{
    public class PostgreSqlValueConverterTests
    {
        [Fact]
        public void Convert_ScalarsPassThrough()
        {
            DateTime now = DateTime.UtcNow;
            Guid id = Guid.NewGuid();

            Assert.Null(PostgreSqlValueConverter.Convert(null));
            Assert.Null(PostgreSqlValueConverter.Convert(DBNull.Value));
            Assert.Equal(42, PostgreSqlValueConverter.Convert(42));
            Assert.Equal(19.99m, PostgreSqlValueConverter.Convert(19.99m));
            Assert.Equal(1.5, PostgreSqlValueConverter.Convert(1.5));
            Assert.Equal("text", PostgreSqlValueConverter.Convert("text"));
            Assert.Equal(now, PostgreSqlValueConverter.Convert(now));
            Assert.Equal(id, PostgreSqlValueConverter.Convert(id));
            Assert.Equal(TimeSpan.FromHours(1), PostgreSqlValueConverter.Convert(TimeSpan.FromHours(1)));
        }

        [Fact]
        public void Convert_NonFiniteNumbersBecomeText()
        {
            Assert.Equal("NaN", PostgreSqlValueConverter.Convert(double.NaN));
            Assert.Equal("Infinity", PostgreSqlValueConverter.Convert(double.PositiveInfinity));
            Assert.Equal("-Infinity", PostgreSqlValueConverter.Convert(float.NegativeInfinity));
        }

        [Fact]
        public void Convert_SpecialTypesBecomeTheirPostgreSqlText()
        {
            Assert.Equal("\\x01ff", PostgreSqlValueConverter.Convert(new byte[] { 1, 255 }));
            Assert.Equal("101", PostgreSqlValueConverter.Convert(new BitArray(new[] { true, false, true })));
            Assert.Equal("10.0.0.1", PostgreSqlValueConverter.Convert(IPAddress.Parse("10.0.0.1")));
            Assert.Equal(BigInteger.Pow(10, 40).ToString(), PostgreSqlValueConverter.Convert(BigInteger.Pow(10, 40)));
        }

        [Fact]
        public void Convert_CollectionsBecomeJson()
        {
            Assert.Equal("[1,2,3]", PostgreSqlValueConverter.Convert(new[] { 1, 2, 3 }));
            Assert.Equal("[\"a\",null]", PostgreSqlValueConverter.Convert(new[] { "a", null }));
            Assert.Equal("[\"1.2.3.4\"]", PostgreSqlValueConverter.Convert(new[] { IPAddress.Parse("1.2.3.4") }));
            Assert.Equal("{\"k\":\"v\"}", PostgreSqlValueConverter.Convert(new Dictionary<string, string?> { ["k"] = "v" }));
        }

        [Theory]
        // -1234.5600 : 2 digits (1234, 5600), weight 0, negative, scale 4
        [InlineData(new byte[] { 0, 2, 0, 0, 0x40, 0, 0, 4, 0x04, 0xD2, 0x15, 0xE0 }, "-1234.5600")]
        // 0.0001 : 1 digit (1), weight -1, positive, scale 4
        [InlineData(new byte[] { 0, 1, 0xFF, 0xFF, 0, 0, 0, 4, 0, 1 }, "0.0001")]
        // 100000000 : 1 digit (1), weight 2 (trailing zero groups omitted), scale 0
        [InlineData(new byte[] { 0, 1, 0, 2, 0, 0, 0, 0, 0, 1 }, "100000000")]
        [InlineData(new byte[] { 0, 0, 0, 0, 0xC0, 0, 0, 0 }, "NaN")]
        public void DecodeNumeric_WritesExactText(byte[] data, string expected)
        {
            Assert.Equal(expected, PostgreSqlValueConverter.DecodeNumeric(data));
        }

        [Theory]
        [InlineData(14, 3, 14_706_000_000L, "1 year 2 mons 3 days 04:05:06")]
        [InlineData(1, 0, 0L, "1 mon")]
        [InlineData(0, -1, -3_600_000_000L, "-1 day -01:00:00")]
        [InlineData(0, 0, 0L, "00:00:00")]
        public void FormatInterval_WritesPostgreSqlText(int months, int days, long microseconds, string expected)
        {
            Assert.Equal(expected, PostgreSqlValueConverter.FormatInterval(new NpgsqlInterval(months, days, microseconds)));
        }
    }
}
