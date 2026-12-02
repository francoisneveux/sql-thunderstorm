using System.Net;
using System.Numerics;
using SqlThunderstorm.Infrastructure.ClickHouse.Service;

namespace SqlThunderstorm.Infrastructure.ClickHouse.Test
{
    public class ClickHouseValueConverterTests
    {
        [Fact]
        public void Convert_ScalarsPassThrough()
        {
            DateTime now = DateTime.UtcNow;

            Assert.Null(ClickHouseValueConverter.Convert(null));
            Assert.Null(ClickHouseValueConverter.Convert(DBNull.Value));
            Assert.Equal(42, ClickHouseValueConverter.Convert(42));
            Assert.Equal(18446744073709551615UL, ClickHouseValueConverter.Convert(ulong.MaxValue));
            Assert.Equal(19.99m, ClickHouseValueConverter.Convert(19.99m));
            Assert.Equal("text", ClickHouseValueConverter.Convert("text"));
            Assert.Equal(now, ClickHouseValueConverter.Convert(now));
        }

        [Fact]
        public void Convert_BigIntegersAndAddressesBecomeText()
        {
            BigInteger big = BigInteger.Pow(2, 200);

            Assert.Equal(big.ToString(), ClickHouseValueConverter.Convert(big));
            Assert.Equal("170141183460469231731687303715884105727", ClickHouseValueConverter.Convert(Int128.MaxValue));
            Assert.Equal("10.0.0.1", ClickHouseValueConverter.Convert(IPAddress.Parse("10.0.0.1")));
        }

        [Fact]
        public void Convert_CompositeValuesBecomeJson()
        {
            Assert.Equal("[1,2,3]", ClickHouseValueConverter.Convert(new[] { 1, 2, 3 }));
            Assert.Equal("[1,255]", ClickHouseValueConverter.Convert(new byte[] { 1, 255 }));
            Assert.Equal("[1,\"a\"]", ClickHouseValueConverter.Convert(Tuple.Create(1, "a")));
            Assert.Equal("{\"k\":[\"1.2.3.4\"]}", ClickHouseValueConverter.Convert(
                new Dictionary<string, IPAddress[]> { ["k"] = [IPAddress.Parse("1.2.3.4")] }));
            Assert.Equal("[\"340282366920938463463374607431768211455\"]", ClickHouseValueConverter.Convert(new[] { UInt128.MaxValue }));
        }
    }
}
