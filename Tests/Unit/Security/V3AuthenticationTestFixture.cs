using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Lextm.SharpSnmpLib.Test;
using Xunit;

namespace Lextm.SharpSnmpLib.Unit.Security
{
    public class V3AuthenticationTestFixture
    {
        private const int Timeout = 5000;
        private const string User = "alice";
        private static readonly byte[] EngineId = { 0x80, 0x00, 0x1F, 0x88, 0x04, 0x01, 0x02, 0x03, 0x04 };
        private static readonly ObjectIdentifier SysName = new("1.3.6.1.2.1.1.5.0");

        public enum Digest
        {
            None,
            Valid,
            Zero,
            Short,
            Long
        }

        private static IPrivacyProvider Provider() => new DefaultPrivacyProvider(new SHA1AuthenticationProvider(new OctetString("authpassphrase")));

        private static SnmpV3Message Build(int messageId, MsgFlag flags, string user, Digest digest, Pdu pdu)
        {
            var message = new SnmpV3Message
            {
                Header = new HeaderData
                {
                    MsgId = messageId,
                    MsgMaxSize = 65507,
                    MsgFlags = flags,
                    MsgSecurityModel = SecurityModel.Usm
                },
                SecurityParameters = new UsmSecurityParameters
                {
                    SecurityName = new OctetString(user),
                    EngineId = EngineId,
                    EngineBoots = 1,
                    EngineTime = 1,
                    AuthParams = digest switch
                    {
                        Digest.None => Memory<byte>.Empty,
                        Digest.Short => new byte[1],
                        Digest.Long => new byte[20],
                        _ => new byte[12]
                    },
                    PrivParams = Memory<byte>.Empty
                },
                Scope = new Scope { ContextEngineId = EngineId, ContextName = string.Empty, Pdu = pdu }
            };
            if (digest == Digest.Valid)
            {
                Provider().AuthenticationProvider.AuthenticateOutgoingMsg(message, new byte[12]);
            }

            return message;
        }

        private static byte[] Notification(bool inform, MsgFlag flags, string user, Digest digest)
        {
            var variables = new VarBindList(new Variable(SysName, new OctetString("value")));
            var enterprise = new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1");
            Pdu pdu = inform
                ? new InformRequestPdu { RequestId = 9, Enterprise = enterprise, TimeStamp = 1, VariableBindings = variables }
                : new TrapV2Pdu { RequestId = 9, Enterprise = enterprise, TimeStamp = 1, VariableBindings = variables };
            return Build(9, flags, user, digest, pdu).Encode();
        }

        private static byte[] Answer(byte[] requestBytes, MsgFlag flags, string user, Digest digest)
        {
            var request = SnmpV3Message.ReadFrom(new AsnReader(requestBytes, AsnEncodingRules.BER));
            var requestId = request.Scope!.Pdu.RequestId;
            if (request.SecurityParameters.EngineId.IsEmpty)
            {
                var unknownEngine = new Variable(new ObjectIdentifier("1.3.6.1.6.3.15.1.1.4.0"), new Counter32(1));
                return Build(request.Header.MsgId, MsgFlag.NoAuthNoPriv, string.Empty, Digest.None,
                    new ReportPdu { RequestId = requestId, VariableBindings = new VarBindList(unknownEngine) }).Encode();
            }

            return Build(request.Header.MsgId, flags, user, digest,
                new ResponsePdu { RequestId = requestId, VariableBindings = new VarBindList(new Variable(SysName, new OctetString("value"))) }).Encode();
        }

        private static async Task<ISnmpMessage> Exchange(Func<ReportMessage, ISnmpMessage> create, Func<byte[], byte[]> answer, UserRegistry? registry = null)
        {
            using var agent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using var source = new CancellationTokenSource(Timeout);
            var endpoint = (IPEndPoint)agent.Client.LocalEndPoint!;
            var report = new ReportMessage(Build(1, MsgFlag.NoAuthNoPriv, string.Empty, Digest.None,
                new ReportPdu { RequestId = 1, VariableBindings = new VarBindList() }));
            var request = create(report);
            var serve = Task.Run(async () =>
            {
                var received = await agent.ReceiveAsync(source.Token);
                await agent.SendAsync(answer(received.Buffer), received.RemoteEndPoint, source.Token);
            });
            try
            {
                return registry == null
                    ? await request.GetResponseAsync(endpoint, source.Token)
                    : await request.GetResponseAsync(endpoint, registry, source.Token);
            }
            finally
            {
                await serve;
            }
        }

        private static ISnmpMessage Get(ReportMessage report) => new GetRequestMessage(
            VersionCode.V3, 100, 200, new OctetString(User), OctetString.Empty, new List<Variable> { new(SysName) }, Provider(), 65507, report);

        private static ISnmpMessage Inform(ReportMessage report) => new InformRequestMessage(
            VersionCode.V3, 100, 200, new OctetString(User), new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1"), 1, new List<Variable>(), Provider(), report);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NotificationWithValidDigestIsValid(bool inform)
        {
            var registry = new UserRegistry().Add(new OctetString(User), Provider());
            var message = Assert.Single(MessageFactory.ParseMessages(Notification(inform, MsgFlag.Auth, User, Digest.Valid), registry));
            Assert.False(message.Parameters.IsInvalid);
            Assert.Equal(Levels.Authentication, message.Header.SecurityLevel);
        }

        [Theory]
        [InlineData(User, Digest.Zero)]
        [InlineData(User, Digest.None)]
        [InlineData(User, Digest.Short)]
        [InlineData(User, Digest.Long)]
        [InlineData("mallory", Digest.Zero)]
        [InlineData("", Digest.Zero)]
        [InlineData("", Digest.None)]
        public void UnverifiedNotificationIsInvalid(string user, Digest digest)
        {
            var registry = new UserRegistry().Add(new OctetString(User), Provider());
            foreach (var inform in new[] { false, true })
            {
                var bytes = Notification(inform, MsgFlag.Auth, user, digest);
                var message = Assert.Single(MessageFactory.ParseMessages(bytes, registry));
                Assert.True(message.Parameters.IsInvalid);
                Assert.Throws<SnmpDecodeException>(() => MessageFactory.ParseMessages(bytes, 0, bytes.Length, registry, throwOnV3SecurityError: true));
            }
        }

        [Theory]
        [InlineData(MsgFlag.Auth, Digest.Zero, true)]
        [InlineData(MsgFlag.Auth, Digest.None, true)]
        [InlineData(MsgFlag.NoAuthNoPriv, Digest.None, false)]
        public void NotificationForUserWithoutAuthentication(MsgFlag flags, Digest digest, bool invalid)
        {
            var registry = new UserRegistry().Add(new OctetString(User), new DefaultPrivacyProvider());
            foreach (var inform in new[] { false, true })
            {
                var message = Assert.Single(MessageFactory.ParseMessages(Notification(inform, flags, User, digest), registry));
                Assert.Equal(invalid, message.Parameters.IsInvalid);
            }
        }

        [Fact]
        public void DiscoveryMessageIsNotInvalid()
        {
            var bytes = new Discovery(1, 2, 65507).ToBytes();
            Assert.False(Assert.Single(MessageFactory.ParseMessages(bytes, new UserRegistry())).Parameters.IsInvalid);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task GetResponseAcceptsAuthenticatedResponse(bool inform)
        {
            var response = await Exchange(inform ? Inform : Get, request => Answer(request, MsgFlag.Auth, User, Digest.Valid));
            Assert.Equal(SnmpType.ResponsePdu, response.TypeCode());
        }

        [Theory]
        [InlineData(MsgFlag.NoAuthNoPriv, User, Digest.None)]
        [InlineData(MsgFlag.NoAuthNoPriv, "", Digest.None)]
        [InlineData(MsgFlag.Auth, User, Digest.Zero)]
        [InlineData(MsgFlag.Auth, User, Digest.None)]
        [InlineData(MsgFlag.Auth, "", Digest.Zero)]
        public async Task GetResponseRejectsForgedResponse(MsgFlag flags, string user, Digest digest)
        {
            foreach (var create in new Func<ReportMessage, ISnmpMessage>[] { Get, Inform })
            {
                var exception = await Record.ExceptionAsync(() => Exchange(create, request => Answer(request, flags, user, digest)));
                Assert.True(exception is SnmpException or SnmpDecodeException, $"unexpected result: {exception}");
            }
        }

        [Fact]
        public async Task GetResponseRejectsOtherVersion()
        {
            // Message ID of the request is 100, which is what a v2c response is matched by.
            await Assert.ThrowsAnyAsync<SnmpException>(() => Exchange(Get, _ => new ResponseMessage(
                100, VersionCode.V2, new OctetString(User), ErrorCode.NoError, 0, new List<Variable> { new(SysName, new OctetString("value")) }).ToBytes()));
        }

        [Fact]
        public async Task GetResponseRejectsRegistryWithoutAuthentication()
        {
            var registry = new UserRegistry().Add(new OctetString(User), new DefaultPrivacyProvider());
            await Assert.ThrowsAsync<SnmpDecodeException>(() => Exchange(Get, request => Answer(request, MsgFlag.Auth, User, Digest.Zero), registry));
        }

        [Fact]
        public async Task GetResponseStillReturnsUnauthenticatedReport()
        {
            var response = await Exchange(Get, _ => Build(100, MsgFlag.NoAuthNoPriv, User, Digest.None, new ReportPdu
            {
                RequestId = 200,
                VariableBindings = new VarBindList(new Variable(Messenger.NotInTimeWindow, new Counter32(1)))
            }).Encode());
            Assert.Equal(SnmpType.ReportPdu, response.TypeCode());
        }

        [Fact]
        public async Task MessengerAcceptsAuthenticatedResponse()
        {
            using var transport = new MockTransport { ResponseBuilder = request => Answer(request, MsgFlag.Auth, User, Digest.Valid) };
            var result = await Messenger.GetV3Async(new IPEndPoint(IPAddress.Loopback, 161), User, Provider(), new List<Variable> { new(SysName) }, string.Empty, transport);
            Assert.Equal("value", Assert.Single(result).Data.ToString());
        }

        [Theory]
        [InlineData(MsgFlag.NoAuthNoPriv, User, Digest.None)]
        [InlineData(MsgFlag.NoAuthNoPriv, "mallory", Digest.None)]
        [InlineData(MsgFlag.Auth, User, Digest.Zero)]
        [InlineData(MsgFlag.Auth, "", Digest.Zero)]
        public async Task MessengerRejectsForgedResponse(MsgFlag flags, string user, Digest digest)
        {
            using var transport = new MockTransport { ResponseBuilder = request => Answer(request, flags, user, digest) };
            await Assert.ThrowsAsync<SnmpMessageProcessingException>(() => Messenger.GetV3Async(
                new IPEndPoint(IPAddress.Loopback, 161), User, Provider(), new List<Variable> { new(SysName) }, string.Empty, transport));
        }
    }
}
