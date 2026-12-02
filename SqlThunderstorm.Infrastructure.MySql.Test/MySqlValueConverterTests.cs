using MySqlConnector;
using SqlThunderstorm.Infrastructure.MySql.Service;

namespace SqlThunderstorm.Infrastructure.MySql.Test
{
    public class MySqlValueConverterTests
    {
        [Fact]
        public void Convert_Scalars_PassThrough()
        {
            DateTime date = new DateTime(2026, 11, 23, 10, 0, 0);

            Assert.Null(MySqlValueConverter.Convert(DBNull.Value));
            Assert.Equal("abc", MySqlValueConverter.Convert("abc"));
            Assert.Equal(42, MySqlValueConverter.Convert(42));
            Assert.Equal(ulong.MaxValue, MySqlValueConverter.Convert(ulong.MaxValue));
            Assert.Equal(19.99m, MySqlValueConverter.Convert(19.99m));
            Assert.Equal(true, MySqlValueConverter.Convert(true));
            Assert.Equal(date, MySqlValueConverter.Convert(date));
            Assert.Equal(TimeSpan.FromHours(-838), MySqlValueConverter.Convert(TimeSpan.FromHours(-838)));
        }

        [Fact]
        public void Convert_Bytes_BecomeHexLiteral()
        {
            Assert.Equal("0x01FF", MySqlValueConverter.Convert(new byte[] { 0x01, 0xFF }));
            Assert.Equal("0x", MySqlValueConverter.Convert(Array.Empty<byte>()));
        }

        [Fact]
        public void Convert_ValidMySqlDateTime_BecomesDateTime()
        {
            MySqlDateTime dateTime = new MySqlDateTime(2026, 11, 23, 10, 5, 6, 0);

            Assert.Equal(new DateTime(2026, 11, 23, 10, 5, 6), MySqlValueConverter.Convert(dateTime));
        }

        [Fact]
        public void Convert_ZeroMySqlDateTime_BecomesItsText()
        {
            Assert.Equal("0000-00-00 00:00:00", MySqlValueConverter.Convert(new MySqlDateTime(0, 0, 0, 0, 0, 0, 0)));
            Assert.Equal("2026-00-15 01:02:03.000500", MySqlValueConverter.Convert(new MySqlDateTime(2026, 0, 15, 1, 2, 3, 500)));
        }
    }
}
