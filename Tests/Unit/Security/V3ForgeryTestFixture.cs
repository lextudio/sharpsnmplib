using System.Diagnostics;
using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Lextm.SharpSnmpLib.Test;
using Xunit;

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

        private static SnmpV3Message Build(int messageId, MsgFlag flags, byte[] engine, int boots, int time, Pdu? pdu) => new()
        {
            Header = new HeaderData { MsgId = messageId, MsgMaxSize = 65507, MsgFlags = flags, MsgSecurityModel = SecurityModel.Usm },
            SecurityParameters = new UsmSecurityParameters
            {
                SecurityName = new OctetString(User),
                EngineId = engine,
                EngineBoots = boots,
                EngineTime = time,
                AuthParams = (flags & MsgFlag.Auth) == 0 ? Memory<byte>.Empty : new byte[12],
                PrivParams = (flags & MsgFlag.Priv) == 0 ? Memory<byte>.Empty : new byte[8]
            },
            Scope = pdu == null ? null : new Scope { ContextEngineId = engine, ContextName = string.Empty, Pdu = pdu },
            EncryptedScopedPdu = pdu == null ? new byte[48] : Memory<byte>.Empty
        };

        private static byte[] Sign(SnmpV3Message message)
        {
            Authenticated().AuthenticationProvider.AuthenticateOutgoingMsg(message, new byte[12]);
            return message.Encode();
        }

        private static byte[] Trap(byte[] engine, int boots, int time) => Sign(Build(1, MsgFlag.Auth, engine, boots, time, new TrapV2Pdu
        {
            RequestId = 1,
            Enterprise = new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1"),
            TimeStamp = 1,
            VariableBindings = new VarBindList(new Variable(SysName, new OctetString("value")))
        }));

        private static byte[] ForgedEncrypted(byte[] engine) => Build(1, MsgFlag.Auth | MsgFlag.Priv, engine, 1, 1, null).Encode();

        private static byte[] PrivacyOnly() => Build(1, MsgFlag.Priv, EngineId, 1, 1, null).Encode();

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

        private static byte[] Answer(byte[] bytes, byte[] engine)
        {
            var request = SnmpV3Message.ReadFrom(new AsnReader(bytes, AsnEncodingRules.BER));
            var requestId = request.Scope!.Pdu.RequestId;
            if (request.SecurityParameters.EngineId.IsEmpty)
            {
                return Build(request.Header.MsgId, MsgFlag.NoAuthNoPriv, EngineId, 1, 1, new ReportPdu
                {
                    RequestId = requestId,
                    VariableBindings = new VarBindList(new Variable(Messenger.UnknownEngineId, new Counter32(1)))
                }).Encode();
            }

            return Sign(Build(request.Header.MsgId, MsgFlag.Auth, engine, 1, 1, new ResponsePdu
            {
                RequestId = requestId,
                VariableBindings = new VarBindList(new Variable(SysName, new OctetString("value")))
            }));
        }

        [Fact]
        public async Task MessengerRejectsResponseOfOtherEngine()
        {
            var endpoint = new IPEndPoint(IPAddress.Loopback, 161);
            var variables = new List<Variable> { new(SysName) };
            using var genuine = new MockTransport { ResponseBuilder = r => Answer(r, EngineId) };
            Assert.Single(await Messenger.GetV3Async(endpoint, User, Authenticated(), variables, string.Empty, genuine));
            using var forged = new MockTransport { ResponseBuilder = r => Answer(r, OtherEngineId) };
            await Assert.ThrowsAsync<SnmpMessageProcessingException>(() => Messenger.GetV3Async(endpoint, User, Authenticated(), variables, string.Empty, forged));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task GetResponseRejectsResponseOfOtherEngine(bool other)
        {
            using var source = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var agent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var serve = Task.Run(async () =>
            {
                var received = await agent.ReceiveAsync(source.Token);
                await agent.SendAsync(Answer(received.Buffer, other ? OtherEngineId : EngineId), received.RemoteEndPoint, source.Token);
            });
            var report = new ReportMessage(Build(1, MsgFlag.NoAuthNoPriv, EngineId, 1, 1, new ReportPdu { RequestId = 1, VariableBindings = new VarBindList() }));
            var request = new GetRequestMessage(VersionCode.V3, 100, 200, new OctetString(User), OctetString.Empty, new List<Variable> { new(SysName) }, Authenticated(), 65507, report);
            var exception = await Record.ExceptionAsync(() => request.GetResponseAsync((IPEndPoint)agent.Client.LocalEndPoint!, source.Token));
            Assert.Equal(other, exception is SnmpException);
            Assert.True(other || exception == null);
            await serve;
        }

        [Fact]
        public void KeysMatchRfc3414()
        {
            var engine = new byte[12];
            engine[11] = 2;
            var password = new OctetString("maplesyrup");
            var md5 = new byte[16];
            new MD5AuthenticationProvider(password).PasswordToKey(password.Octets, engine, md5);
            Assert.Equal("526F5EED9FCCE26F8964C2930787D82B", Convert.ToHexString(md5));
            var sha = new byte[20];
            new SHA1AuthenticationProvider(password).PasswordToKey(password.Octets, engine, sha);
            Assert.Equal("6695FEBC9288E36282235FC7151F128497B38F3F", Convert.ToHexString(sha));
        }

        public static TheoryData<string, string> Combinations()
        {
            var data = new TheoryData<string, string>();
            foreach (var privacy in new[] { "DES", "3DES", "AES", "AES192", "AES256" })
            {
                foreach (var authentication in new[] { "MD5", "SHA1", "SHA256", "SHA384", "SHA512" })
                {
                    data.Add(privacy, authentication);
                }
            }

            return data;
        }

        [Theory]
        [MemberData(nameof(Combinations))]
        public void PrivacyProviderCanBeShared(string privacy, string authentication)
        {
            var password = new OctetString("authpassphrase");
            var secret = new OctetString("privpassphrase");
            IAuthenticationProvider provider = authentication switch
            {
                "MD5" => new MD5AuthenticationProvider(password),
                "SHA1" => new SHA1AuthenticationProvider(password),
                "SHA256" => new SHA256AuthenticationProvider(password),
                "SHA384" => new SHA384AuthenticationProvider(password),
                _ => new SHA512AuthenticationProvider(password)
            };
            IPrivacyProvider shared = privacy switch
            {
                "DES" => new DESPrivacyProvider(secret, provider),
                "3DES" => new TripleDESPrivacyProvider(secret, provider),
                "AES" => new AESPrivacyProvider(secret, provider),
                "AES192" => new AES192PrivacyProvider(secret, provider),
                _ => new AES256PrivacyProvider(secret, provider)
            };
            var registry = new UserRegistry().Add(new OctetString(User), shared);
            var failures = 0;
            Parallel.For(0, 1000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            {
                var report = new ReportMessage(Build(1, MsgFlag.NoAuthNoPriv, EngineId, i, i * 7, new ReportPdu { RequestId = 1, VariableBindings = new VarBindList() }));
                var request = new GetRequestMessage(VersionCode.V3, 100, 200, new OctetString(User), OctetString.Empty, new List<Variable> { new(SysName) }, shared, 65507, report);
                var parsed = Parse(request.ToBytes(), registry);
                if (parsed.Parameters.IsInvalid || parsed.Pdu().Variables[0].Id != SysName)
                {
                    Interlocked.Increment(ref failures);
                }
            });
            Assert.Equal(0, failures);
        }

        [Fact]
        public void TrapV1UsesApplicationTypes()
        {
            // Agent address 1.2.3.4 is an IpAddress (0x40), time stamp 5 is TimeTicks (0x43).
            var bytes = Convert.FromHexString("303202010004067075626C6963A42506032B0601400401020304020106020101430105300F300D06082B06010201010500020104");
            var message = Assert.IsType<SnmpV1Message>(Parse(bytes, new UserRegistry()));
            var trap = Assert.IsType<TrapPdu>(message.Pdu);
            Assert.Equal(IPAddress.Parse("1.2.3.4"), trap.AgentAddress);
            Assert.Equal(5U, trap.TimeStamp);
            var written = new TrapV1Message(VersionCode.V1, IPAddress.Parse("1.2.3.4"), new OctetString("public"), new ObjectIdentifier("1.3.6.1"), GenericCode.EnterpriseSpecific, 1, 5, new List<Variable> { new(SysName, new Integer32(4)) });
            Assert.Equal(Convert.ToHexString(bytes), Convert.ToHexString(written.ToBytes()));
        }
    }
}
