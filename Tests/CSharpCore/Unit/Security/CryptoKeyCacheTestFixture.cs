using Lextm.SharpSnmpLib.Security;
using Xunit;

namespace Lextm.SharpSnmpLib.Unit.Security
{
    public class CryptoKeyCacheTestFixture
    {
        [Fact]
        public void EngineIdsWithTheSameDigitsDoNotShareAKey()
        {
            var cache = new CryptoKeyCache(10);
            var password = new byte[] { 1 };
            cache.AddValueToCache(password, new byte[] { 1, 23 }, new byte[] { 42 });

            Assert.False(cache.TryGetCachedValue(password, new byte[] { 12, 3 }, out _));
            Assert.False(cache.TryGetCachedValue(password, new byte[] { 123 }, out _));
            Assert.True(cache.TryGetCachedValue(password, new byte[] { 1, 23 }, out _));
        }
    }
}
