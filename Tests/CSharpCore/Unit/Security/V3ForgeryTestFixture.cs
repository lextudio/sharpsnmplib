using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;

#pragma warning disable 1591, 0618
namespace Lextm.SharpSnmpLib.Unit.Security
{
    public class V3ForgeryTestFixture
    {
        private const string User = "alice";
        private static readonly ObjectIdentifier SysName = new("1.3.6.1.2.1.1.5.0");
        private static readonly byte[] EngineId = { 0x80, 0x00, 0x1F, 0x88, 0x04, 0x01, 0x02, 0x03, 0x04 };
        private static readonly byte[] OtherEngineId = { 0x80, 0x00, 0x1F, 0x88, 0x04, 0x09, 0x09, 0x09, 0x09 };

        private static IPrivacyProvider Authenticated() => new DefaultPrivacyProvider(new SHA1AuthenticationProvider(new OctetString("authpassphrase")));

        private static ISnmpMessage Parse(byte[] bytes, UserRegistry registry) => Assert.Single(MessageFactory.ParseMessages(bytes, registry));

        private static List<Variable> Values() => new() { new Variable(SysName, new OctetString("value")) };

        // The response class writes any PDU, which is enough to build messages of other engines.
        private static byte[] Signed(byte[] engine, int boots, int time, ISnmpPdu pdu)
            => new ResponseMessage(
                VersionCode.V3,
                new Header(new Integer32(100), new Integer32(65507), Levels.Authentication),
                new SecurityParameters(new OctetString(engine), new Integer32(boots), new Integer32(time), new OctetString(User), new OctetString(new byte[12]), OctetString.Empty),
                new Scope(new OctetString(engine), OctetString.Empty, pdu),
                Authenticated(),
                true,
                null).ToBytes();

        private static byte[] Trap(byte[] engine, int boots, int time)
            => Signed(engine, boots, time, new TrapV2Pdu(1, new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1"), 1, Values()));

        private static byte[] Encrypted(Levels level, byte[] engine, int digest)
            => new Sequence(
                null,
                new Integer32(3),
                new Header(new Integer32(1), new Integer32(65507), level).GetData(VersionCode.V3),
                new SecurityParameters(new OctetString(engine), new Integer32(1), new Integer32(1), new OctetString(User), new OctetString(new byte[digest]), new OctetString(new byte[8])).GetData(VersionCode.V3),
                new OctetString(new byte[48])).ToBytes();

        private static byte[] ForgedEncrypted(byte[] engine) => Encrypted(Levels.Authentication | Levels.Privacy, engine, 12);

        private static byte[] PrivacyOnly() => Encrypted(Levels.Privacy, EngineId, 0);

        [Fact]
        public void TimeWindowFollowsRfc3414()
        {
            long now = 1000;
            var window = new EngineTimeWindow(() => now);
            var engine = new byte[] { 1, 2, 3, 4, 5 };
            Assert.True(window.Accept(engine, 2, 500));
            Assert.True(window.Accept(engine, 2, 350));
            Assert.False(window.Accept(engine, 2, 349));
            Assert.False(window.Accept(engine, 1, 9999));
            now += 100;
            Assert.True(window.Accept(engine, 2, 450));
            Assert.False(window.Accept(engine, 2, 449));
            now += 51;
            Assert.False(window.Accept(engine, 2, 500));
            Assert.True(window.Accept(engine, 3, 0));
            Assert.False(window.Accept(engine, 2, 9999));
            Assert.True(window.Accept(new byte[] { 9, 9, 9, 9, 9 }, 1, 1));
            Assert.False(window.Accept(new byte[] { 8 }, int.MaxValue, 1));
            Assert.False(window.Accept(new byte[] { 8 }, -1, 1));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public void ReplayedTrapIsInvalid(bool check, bool invalid)
        {
            var registry = new UserRegistry { CheckTimeWindow = check };
            registry.Add(new OctetString(User), Authenticated());
            var captured = Trap(EngineId, 1, 1000);
            Assert.False(Parse(captured, registry).Parameters.IsInvalid);
            Assert.False(Parse(Trap(EngineId, 1, 2000), registry).Parameters.IsInvalid);
            Assert.Equal(invalid, Parse(captured, registry).Parameters.IsInvalid);
            Assert.False(Parse(Trap(EngineId, 2, 5), registry).Parameters.IsInvalid);
        }

        [Fact]
        public void ForgedTrapDoesNotMoveTheClock()
        {
            var registry = new UserRegistry { CheckTimeWindow = true };
            registry.Add(new OctetString(User), Authenticated());
            var forged = Trap(EngineId, 1, 9000);
            forged[forged.Length - 1] ^= 1;
            Assert.True(Parse(forged, registry).Parameters.IsInvalid);
            Assert.False(Parse(Trap(EngineId, 1, 1000), registry).Parameters.IsInvalid);
        }

        [Fact]
        public void ForgedEngineIdsAreCheap()
        {
            var registry = new UserRegistry();
            registry.Add(new OctetString(User), new AES256PrivacyProvider(new OctetString("privpassphrase"), new SHA1AuthenticationProvider(new OctetString("authpassphrase"))));
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 2000; i++)
            {
                var engine = (byte[])EngineId.Clone();
                BitConverter.GetBytes(i).CopyTo(engine, 5);
                Assert.True(Parse(ForgedEncrypted(engine), registry).Parameters.IsInvalid);
            }

            // Each password expansion takes milliseconds, so one per message takes much longer.
            Assert.True(watch.ElapsedMilliseconds < 3000, $"{watch.ElapsedMilliseconds} ms");
        }

        [Fact]
        public void PrivacyWithoutAuthenticationIsInvalid()
        {
            var registry = new UserRegistry();
            registry.Add(new OctetString(User), new AESPrivacyProvider(new OctetString("privpassphrase"), new SHA1AuthenticationProvider(new OctetString("authpassphrase"))));
            Assert.True(Parse(PrivacyOnly(), registry).Parameters.IsInvalid);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ResponseOfOtherEngineIsRejected(bool other)
        {
            using var agent = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveTimeout = 5000 };
            agent.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            var serve = Task.Run(() =>
            {
                EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                agent.ReceiveFrom(new byte[2000], ref remote);
                agent.SendTo(Signed(other ? OtherEngineId : EngineId, 1, 1, new ResponsePdu(200, ErrorCode.NoError, 0, Values())), remote);
            });
            var report = new ReportMessage(
                VersionCode.V3,
                new Header(new Integer32(1), new Integer32(65507), 0),
                new SecurityParameters(new OctetString(EngineId), new Integer32(1), new Integer32(1), OctetString.Empty, OctetString.Empty, OctetString.Empty),
                new Scope(new OctetString(EngineId), OctetString.Empty, new ReportPdu(1, ErrorCode.NoError, 0, Values())),
                DefaultPrivacyProvider.DefaultPair,
                null);
            var request = new GetRequestMessage(VersionCode.V3, 100, 200, new OctetString(User), OctetString.Empty, new List<Variable> { new(SysName) }, Authenticated(), 65507, report);
            var exception = Record.Exception(() => request.GetResponse(5000, (IPEndPoint)agent.LocalEndPoint));
            Assert.Equal(other, exception is ErrorException);
            Assert.True(other || exception == null);
            await serve;
        }

        [Fact]
        public void WrongPasswordIsNotADecryptionError()
        {
            // Agents report an unknown type as decryption error, and an invalid message as wrong digest.
            IPrivacyProvider Provider(string password) => new AESPrivacyProvider(new OctetString("privpassphrase"), new SHA1AuthenticationProvider(new OctetString(password)));
            var trap = new TrapV2Message(
                VersionCode.V3, 1, 1, new OctetString(User), new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1"), 1, Values(), Provider("wrongpassphrase"), 65507, new OctetString(EngineId), 1, 1);
            var message = Parse(trap.ToBytes(), new UserRegistry().Add(new OctetString(User), Provider("authpassphrase")));
            Assert.Equal(SnmpType.TrapV2Pdu, message.TypeCode());
            Assert.True(message.Parameters.IsInvalid);
        }

        [Fact]
        public void KeysMatchRfc3414()
        {
            var engine = new byte[12];
            engine[11] = 2;
            var password = new OctetString("maplesyrup");
            Assert.Equal("52-6F-5E-ED-9F-CC-E2-6F-89-64-C2-93-07-87-D8-2B", BitConverter.ToString(new MD5AuthenticationProvider(password).PasswordToKey(password.GetRaw(), engine)));
            Assert.Equal("66-95-FE-BC-92-88-E3-62-82-23-5F-C7-15-1F-12-84-97-B3-8F-3F", BitConverter.ToString(new SHA1AuthenticationProvider(password).PasswordToKey(password.GetRaw(), engine)));
        }

        [Fact]
        public void SaltGeneratorsDoNotStartAlike()
        {
            var salts = new HashSet<string>();
            for (var i = 0; i < 100; i++)
            {
                Assert.True(salts.Add(BitConverter.ToString(new SaltGenerator().GetSaltBytes())));
            }
        }

#if NET6_0_OR_GREATER
        [Theory]
        [InlineData(0x04)]
        [InlineData(0x05)]
        [InlineData(0x06)]
        [InlineData(0x44)]
        [InlineData(0x80)]
        public void HugeLengthIsNotAllocated(byte type)
        {
            var bytes = new byte[] { type, 0x84, 0x1D, 0xCD, 0x65, 0x00 };
            var before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<SnmpException>(() => MessageFactory.ParseMessages(bytes, new UserRegistry()));
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1000000);
        }
#endif
    }
}
#pragma warning restore 1591, 0618
