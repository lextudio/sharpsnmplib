using System;
using Lextm.SharpSnmpLib.Security;
using Xunit;

namespace Lextm.SharpSnmpLib.Unit.Security
{
    public class KeyExtensionTestFixture
    {
        // draft-reeder-snmpv3-usm-3desede-00 Appendix B.1, MD5 case.
        [Fact]
        public void Md5KeyExtensionMatchesTheDraftVector()
        {
            var passcode = new OctetString("maplesyrup");
            var engineId = new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2 };
            var provider = new TripleDESPrivacyProvider(passcode, new MD5AuthenticationProvider(passcode));

            var key = provider.PasswordToKey(passcode.GetRaw(), engineId);

            Assert.Equal(
                "526F5EED9FCCE26F8964C2930787D82B79EFF44A90650EE0A3A40ABFAC5ACC12",
                BitConverter.ToString(key).Replace("-", string.Empty));
        }
    }
}
