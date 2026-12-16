using System.Collections.Generic;
using System.Linq;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;

#pragma warning disable 1591, 0618
namespace Lextm.SharpSnmpLib.Unit.Messaging
{
    // Depths are kept <= 1000 so a regression fails the test instead of overflowing the stack of the test host.
    public class MaliciousNestingTestFixture
    {
        private static byte[] Tlv(byte tag, byte[] c)
        {
            var h = new List<byte> { tag };
            if (c.Length < 0x80)
            {
                h.Add((byte)c.Length);
            }
            else
            {
                var lb = new List<byte>();
                var v = c.Length;
                while (v > 0)
                {
                    lb.Insert(0, (byte)(v & 0xff));
                    v >>= 8;
                }

                h.Add((byte)(0x80 | lb.Count));
                h.AddRange(lb);
            }

            return h.Concat(c).ToArray();
        }

        private static byte[] NestedPduMessage(int levels, byte pduTag)
        {
            byte[] i0 = { 0x02, 0x01, 0x00 };
            byte[] node = { 0x30, 0x00 };
            for (var i = 0; i < levels; i++)
            {
                node = Tlv(pduTag, i0.Concat(i0).Concat(i0).Concat(Tlv(0x30, node)).ToArray());
            }

            return Tlv(0x30, i0.Concat(Tlv(0x04, new byte[] { 0x70, 0x75, 0x62 })).Concat(node).ToArray());
        }

        private static byte[] ValidV2cGet()
        {
            byte[] oid = { 0x06, 0x08, 0x2B, 0x06, 0x01, 0x02, 0x01, 0x01, 0x01, 0x00 };
            var varbind = Tlv(0x30, oid.Concat(new byte[] { 0x05, 0x00 }).ToArray());
            var varbinds = Tlv(0x30, varbind.Concat(varbind).ToArray());
            byte[] i0 = { 0x02, 0x01, 0x00 };
            var pdu = Tlv(0xA0, i0.Concat(i0).Concat(i0).Concat(varbinds).ToArray());
            return Tlv(0x30, new byte[] { 0x02, 0x01, 0x01 }.Concat(Tlv(0x04, new byte[] { 0x70, 0x75, 0x62 })).Concat(pdu).ToArray());
        }

        [Theory]
        [InlineData(100, (byte)0xA0)]
        [InlineData(900, (byte)0xA0)]
        [InlineData(100, (byte)0xA2)]
        [InlineData(900, (byte)0xA2)]
        [InlineData(100, (byte)0xA5)]
        [InlineData(900, (byte)0xA5)]
        public void NestedPdusAreRejected(int levels, byte tag)
        {
            Assert.Throws<SnmpException>(() => MessageFactory.ParseMessages(NestedPduMessage(levels, tag), new UserRegistry()));
        }

        [Fact]
        public void ValidMessageStillParses()
        {
            var messages = MessageFactory.ParseMessages(ValidV2cGet(), new UserRegistry());
            Assert.Single(messages);
            Assert.Equal(2, messages[0].Variables().Count);
        }

        [Fact]
        public void DepthCounterDoesNotLeakAfterRejection()
        {
            for (var i = 0; i < 5; i++)
            {
                Assert.Throws<SnmpException>(() => MessageFactory.ParseMessages(NestedPduMessage(900, 0xA0), new UserRegistry()));
                Assert.Single(MessageFactory.ParseMessages(ValidV2cGet(), new UserRegistry()));
            }
        }
    }
}
#pragma warning restore 1591, 0618
