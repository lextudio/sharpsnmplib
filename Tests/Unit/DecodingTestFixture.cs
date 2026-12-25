using System.Formats.Asn1;
using System.Net;
using System.Security.Cryptography;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;

namespace Lextm.SharpSnmpLib.Unit
{
    public class DecodingTestFixture
    {
        private static readonly byte[] One = [2, 1, 1];
        private static readonly byte[] Zero = [2, 1, 0];
        private static readonly byte[] Community = [4, 1, (byte)'p'];
        private static readonly byte[] Id = [6, 1, 0x2B];

        private static byte[] Tlv(byte tag, params byte[][] parts)
        {
            var content = parts.SelectMany(part => part).ToArray();
            byte[] length = content.Length < 128
                ? [(byte)content.Length]
                : [0x82, (byte)(content.Length >> 8), (byte)content.Length];
            return [tag, .. length, .. content];
        }

        private static byte[] Response(params byte[][] values) => Tlv(
            0x30,
            One,
            Community,
            Tlv(0xA2, One, Zero, Zero, Tlv(0x30, values.Select(value => Tlv(0x30, Id, value)).ToArray())));

        private static ISnmpMessage Parse(byte[] bytes)
            => Assert.Single(MessageFactory.ParseMessages(bytes, new UserRegistry()));

        [Theory]
        [InlineData("02020005", "5", SnmpType.Integer32)]
        [InlineData("0202FFFB", "-5", SnmpType.Integer32)]
        [InlineData("020480000000", "-2147483648", SnmpType.Integer32)]
        [InlineData("0205FF80000000", "-2147483648", SnmpType.Integer32)]
        [InlineData("41020005", "5", SnmpType.Counter32)]
        [InlineData("4104FFFFFFFF", "4294967295", SnmpType.Counter32)]
        [InlineData("410500FFFFFFFF", "4294967295", SnmpType.Counter32)]
        [InlineData("4204FFFFFFFF", "4294967295", SnmpType.Gauge32)]
        [InlineData("470105", "5", SnmpType.Gauge32)]
        [InlineData("4302012C", "00:00:03", SnmpType.TimeTicks)]
        [InlineData("4608FFFFFFFFFFFFFFFF", "18446744073709551615", SnmpType.Counter64)]
        [InlineData("460900FFFFFFFFFFFFFFFF", "18446744073709551615", SnmpType.Counter64)]
        [InlineData("400401020304", "1.2.3.4", SnmpType.IPAddress)]
        [InlineData("44079F78043F000000", "9F 78 04 3F 00 00 00", SnmpType.Opaque)]
        [InlineData("0403616263", "abc", SnmpType.OctetString)]
        [InlineData("06032B0601", "1.3.6.1", SnmpType.ObjectIdentifier)]
        [InlineData("0500", "Null", SnmpType.Null)]
        [InlineData("8000", "NoSuchObject", SnmpType.NoSuchObject)]
        [InlineData("8100", "NoSuchInstance", SnmpType.NoSuchInstance)]
        [InlineData("8200", "EndOfMibView", SnmpType.EndOfMibView)]
        [InlineData("3006020105040161", "SNMP SEQUENCE: 5; a; ", SnmpType.Sequence)]
        public void ValuesAreDecodedAsInVersion12(string hex, string text, SnmpType type)
        {
            var encoded = Convert.FromHexString(hex);

            var data = Assert.Single(Parse(Response(encoded)).Pdu().Variables).Data;
            Assert.Equal(type, data.TypeCode);
            Assert.Equal(text, data.ToString());

            var direct = DataFactory.CreateSnmpData(encoded);
            Assert.Equal(type, direct.TypeCode);
            Assert.Equal(text, direct.ToString());
            Assert.Equal(text, DataFactory.CreateSnmpData(data.ToBytes()).ToString());
        }

        [Theory]
        [InlineData("0200")] // no content
        [InlineData("02050100000000")] // more than 32 bits
        [InlineData("42050100000000")]
        [InlineData("4609010000000000000000")] // more than 64 bits
        [InlineData("4003010203")] // an address of 3 bytes
        [InlineData("450101")] // NsapAddress, which RFC 1902 removed
        [InlineData("0101FF")] // BOOLEAN
        [InlineData("05000500")] // two values
        [InlineData("A00B0201010201000201003000")] // a PDU
        public void UnsupportedValuesAreReported(string hex)
        {
            var bytes = Response(One, Convert.FromHexString(hex), One);

            var exception = Assert.Throws<SnmpDecodeException>(() => Parse(bytes));
            Assert.IsAssignableFrom<SnmpException>(exception);
            Assert.IsType<AsnContentException>(exception.InnerException);
        }

        [Fact]
        public void AllVariablesAreKept()
        {
            var bytes = Response(One, [0x44, 1, 1], [0x47, 1, 2], [0x30, 0], One);
            Assert.Equal(5, Parse(bytes).Pdu().Variables.Count);
        }

        [Fact]
        public void NestingIsLimited()
        {
            static byte[] Nest(int levels) => levels == 0 ? One : Tlv(0x30, Nest(levels - 1));

            Assert.Single(Parse(Response(Nest(32))).Pdu().Variables);
            Assert.Throws<SnmpDecodeException>(() => Parse(Response(Nest(33))));
            Assert.Throws<SnmpDecodeException>(() => DataFactory.CreateSnmpData(Nest(2000)));
        }

        [Fact]
        public void DataAfterTheLastFieldIsReported()
        {
            var empty = Tlv(0x30);
            Assert.Throws<SnmpDecodeException>(() => Parse(Tlv(0x30, One, Community, Tlv(0xA2, One, Zero, Zero, empty, One))));
            Assert.Throws<SnmpDecodeException>(() => Parse(Tlv(0x30, One, Community, Tlv(0xA2, One, Zero, Zero, empty), One)));
        }

        [Fact]
        public void PaddedRequestIdIsAccepted()
        {
            var bytes = Tlv(0x30, One, Community, Tlv(0xA2, [2, 2, 0, 5], Zero, Zero, Tlv(0x30)));
            var message = Parse(bytes);
            Assert.Equal(5, message.RequestId());
            Assert.Equal(bytes, message.ToBytes());
        }

        [Theory]
        [InlineData(0xA6)]
        [InlineData(0xA7)]
        public void NotificationWithoutHeaderIsReported(byte pdu)
        {
            Assert.Throws<SnmpDecodeException>(() => Parse(Tlv(0x30, One, Community, Tlv(pdu, One, Zero, Zero, Tlv(0x30)))));
        }

        [Fact]
        public void FactoryReadsPduAndMessage()
        {
            Assert.IsType<GetRequestPdu>(DataFactory.CreateSnmpData(Tlv(0xA0, One, Zero, Zero, Tlv(0x30))));

            var message = Assert.IsType<Sequence>(DataFactory.CreateSnmpData(Response(One)));
            Assert.Equal(3, message.Length);
            Assert.IsType<ResponsePdu>(message[2]);
        }

        [Fact]
        public void ScopeIsReadFromSequence()
        {
            var scope = new Scope(new OctetString("engine"), new OctetString("context"), new GetNextRequestPdu(7, [new Variable("1.3.6.1")]));

            var copy = new Scope((Sequence)DataFactory.CreateSnmpData(scope.Encode()));

            Assert.IsType<GetNextRequestPdu>(copy.Pdu);
            Assert.Equal("context", copy.ContextName);
            Assert.Equal(scope.Encode(), copy.Encode());
        }

        [Fact]
        public void ValuesAreComparedByContent()
        {
            Assert.Equal(new IP("1.2.3.4"), new IP([1, 2, 3, 4]));
            Assert.Equal(new IP("1.2.3.4").GetHashCode(), new IP([1, 2, 3, 4]).GetHashCode());
            Assert.NotEqual(new IP("1.2.3.4"), new IP("1.2.3.5"));
            Assert.Equal(new Opaque([1, 2]), new Opaque([1, 2]));
            Assert.Equal(new Opaque([1, 2]).GetHashCode(), new Opaque([1, 2]).GetHashCode());
            Assert.Equal(default(IP), default(IP));
        }

        [Fact]
        public void ParsedMessagesAreDescribed()
        {
            var variables = new List<Variable> { new("1.3.6.1", new Integer32(5)) };
            var request = new GetRequestMessage(1, VersionCode.V2, new OctetString("public"), variables);
            var trap = new TrapV1Message(VersionCode.V1, IPAddress.Loopback, new OctetString("public"), new ObjectIdentifier("1.3.6.1"), GenericCode.ColdStart, 0, 1, variables);

            Assert.Equal("Variable: Id: 1.3.6.1; Data: 5", variables[0].ToString());
            Assert.Equal(request.ToString(), Parse(request.ToBytes()).ToString());
            Assert.Equal(trap.ToString(), Parse(trap.ToBytes()).ToString());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DigestCoversTheReceivedBytes(bool tampered)
        {
            const int DigestLength = 12;
            byte[] engineId = [0x80, 0, 0x1F, 0x88, 1];
            var auth = new SHA1AuthenticationProvider(new OctetString("authentication"));

            // Engine boots has a leading zero that this library would not write.
            var security = Tlv(0x30, Tlv(4, engineId), [2, 2, 0, 1], One, Tlv(4, "user"u8.ToArray()), Tlv(4, new byte[DigestLength]), Tlv(4));
            var scope = Tlv(0x30, Tlv(4, engineId), Tlv(4), Tlv(0xA2, One, Zero, Zero, Tlv(0x30, Tlv(0x30, Id, One))));
            var header = Tlv(0x30, One, [2, 2, 0x7F, 0xFF], [4, 1, 1], [2, 1, 3]);
            var bytes = Tlv(0x30, [2, 1, 3], header, Tlv(4, security), scope);

            var key = new byte[auth.DigestSize];
            auth.PasswordToKey("authentication"u8.ToArray(), engineId, key);
            var digest = HMACSHA1.HashData(key, bytes);
            var digestOffset = bytes.Length - scope.Length - 2 - DigestLength;
            digest.AsSpan(0, DigestLength).CopyTo(bytes.AsSpan(digestOffset));
            if (tampered)
            {
                bytes[^1] ^= 1;
            }

            var users = new UserRegistry();
            users.Add(new OctetString("user"), new DefaultPrivacyProvider(auth));
            var message = Assert.Single(MessageFactory.ParseMessages(bytes, users));

            Assert.Equal(tampered, message.Parameters.IsInvalid);
            Assert.Equal(bytes, message.ToBytes());
        }

        [Fact]
        public void DumpShowsEveryValue()
        {
            var bytes = Response([4, 2, (byte)'h', (byte)'i'], [0x47, 1, 2], [0x45, 1, 9], [0x40, 4, 1, 2, 3, 4]);

            var values = BERUtils.Dump(bytes).Select(member => member.ValueLabel).ToList();

            Assert.Contains("6869", values);
            Assert.Contains("2", values);
            Assert.Contains("09", values);
            Assert.Contains("1.2.3.4", values);
        }
    }
}
