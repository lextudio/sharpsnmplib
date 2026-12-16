using System;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;

#pragma warning disable 1591, 0618
namespace Lextm.SharpSnmpLib.Unit.Messaging
{
    public class MalformedV3ParsingTestFixture
    {
        [Theory]
        [InlineData("3039020103300C0201010201DC040104020143041330110400020100020100020100020100020100301104000400A00B0201010201000201003000")]
        [InlineData("3039020103300C0201010201DC040004020103041330110400020100020100020100020100020100301104000400A00B0201010201000201003000")]
        [InlineData("3039020103300C0201010201DC040104020103041330080400020100020100020100020100020100301104000400A00B0201010201000201003000")]
        public void MalformedV3HeaderOrSecurityParametersThrowSnmpException(string hex)
        {
            var bytes = new byte[hex.Length / 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }

            Assert.Throws<SnmpException>(() => MessageFactory.ParseMessages(bytes, new UserRegistry()));
        }
    }
}
#pragma warning restore 1591, 0618
