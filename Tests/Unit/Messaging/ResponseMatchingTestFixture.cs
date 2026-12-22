using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Lextm.SharpSnmpLib.Test;
using Xunit;

namespace Lextm.SharpSnmpLib.Unit.Messaging
{
    public class ResponseMatchingTestFixture
    {
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
        private static readonly OctetString Community = new("public");
        private static readonly ObjectIdentifier SysName = new("1.3.6.1.2.1.1.5.0");
        private static readonly IPEndPoint Dummy = new(IPAddress.Loopback, 161);
        private static readonly byte[] EngineId = { 0x80, 0x00, 0x1F, 0x88, 0x04, 0x01, 0x02, 0x03, 0x04 };

        private static List<Variable> Query() => new() { new(SysName) };

        private static byte[] Answer(byte[] request, VersionCode version, string community, string value)
        {
            var parsed = Assert.Single(MessageFactory.ParseMessages(request, new UserRegistry()));
            return new ResponseMessage(parsed.RequestId(), version, new OctetString(community), ErrorCode.NoError, 0,
                new List<Variable> { new(SysName, new OctetString(value)) }).ToBytes();
        }

        // Answers one request. The stray answer comes first and from another port.
        private static async Task Serve(UdpClient agent, Func<byte[], byte[]>? stray, Func<byte[], byte[]>? genuine, CancellationToken token)
        {
            var received = await agent.ReceiveAsync(token);
            if (stray != null)
            {
                using var other = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                await other.SendAsync(stray(received.Buffer), received.RemoteEndPoint, token);
            }

            if (genuine != null)
            {
                await agent.SendAsync(genuine(received.Buffer), received.RemoteEndPoint, token);
            }
        }

        private static async Task<ISnmpMessage> Exchange(VersionCode version, Func<byte[], byte[]>? stray, Func<byte[], byte[]>? genuine)
        {
            using var source = new CancellationTokenSource(Limit);
            using var agent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var serve = Serve(agent, stray, genuine, source.Token);
            try
            {
                return await new GetRequestMessage(1234, version, Community, Query())
                    .GetResponseAsync((IPEndPoint)agent.Client.LocalEndPoint!, source.Token);
            }
            finally
            {
                await serve;
            }
        }

        [Theory]
        [InlineData(VersionCode.V1)]
        [InlineData(VersionCode.V2)]
        public async Task GetResponseIgnoresOtherSources(VersionCode version)
        {
            var response = await Exchange(version, r => Answer(r, version, "public", "forged"), r => Answer(r, version, "public", "genuine"));
            Assert.Equal("genuine", response.Pdu().Variables[0].Data.ToString());
        }

        [Theory]
        [InlineData(VersionCode.V1, VersionCode.V1, "other")]
        [InlineData(VersionCode.V2, VersionCode.V2, "other")]
        [InlineData(VersionCode.V1, VersionCode.V2, "public")]
        [InlineData(VersionCode.V2, VersionCode.V1, "public")]
        public async Task GetResponseRejectsOtherCommunityOrVersion(VersionCode request, VersionCode response, string community)
        {
            await Assert.ThrowsAsync<SnmpException>(() => Exchange(request, null, r => Answer(r, response, community, "forged")));
        }

        [Theory]
        [InlineData(false, "genuine")]
        [InlineData(true, "forged")]
        public async Task TransportSourceCheckCanBeTurnedOff(bool acceptAnySource, string expected)
        {
            using var source = new CancellationTokenSource(Limit);
            using var agent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var endpoint = (IPEndPoint)agent.Client.LocalEndPoint!;
            var serve = Serve(agent, r => Answer(r, VersionCode.V2, "public", "forged"), r => Answer(r, VersionCode.V2, "public", "genuine"), source.Token);
            using var transport = new BasicUdpTransport(endpoint) { AcceptAnySource = acceptAnySource };
            var result = await Messenger.GetAsync(VersionCode.V2, endpoint, Community, Query(), transport).WaitAsync(Limit, TestContext.Current.CancellationToken);
            Assert.Equal(expected, Assert.Single(result).Data.ToString());
            await serve;
        }

        [Theory]
        [InlineData(VersionCode.V1)]
        [InlineData(VersionCode.V2)]
        public async Task MessengerRejectsOtherCommunity(VersionCode version)
        {
            using var transport = new MockTransport { ResponseBuilder = r => Answer(r, version, "other", "forged") };
            await Assert.ThrowsAsync<SnmpMessageProcessingException>(() => Messenger.GetAsync(version, Dummy, Community, Query(), transport));
        }

        [Theory]
        [InlineData(VersionCode.V1)]
        [InlineData(VersionCode.V2)]
        public async Task MessengerRejectsNonResponse(VersionCode version)
        {
            using var transport = new MockTransport { ResponseBuilder = r => r };
            await Assert.ThrowsAsync<SnmpMessageProcessingException>(() => Messenger.GetAsync(version, Dummy, Community, Query(), transport));
        }

        private static byte[] AnswerV3(byte[] bytes, bool notInTime)
        {
            var request = SnmpV3Message.ReadFrom(new AsnReader(bytes, AsnEncodingRules.BER));
            var requestId = request.Scope!.Pdu.RequestId;
            var discovery = request.SecurityParameters.EngineId.IsEmpty;
            Pdu pdu = discovery || notInTime
                ? new ReportPdu
                {
                    RequestId = requestId,
                    VariableBindings = new VarBindList(new Variable(discovery ? Messenger.UnknownEngineId : Messenger.NotInTimeWindow, new Counter32(1)))
                }
                : new ResponsePdu { RequestId = requestId, VariableBindings = new VarBindList(new Variable(SysName, new OctetString("value"))) };
            return new SnmpV3Message
            {
                Header = new HeaderData { MsgId = request.Header.MsgId, MsgMaxSize = 65507, MsgFlags = MsgFlag.NoAuthNoPriv, MsgSecurityModel = SecurityModel.Usm },
                SecurityParameters = new UsmSecurityParameters
                {
                    SecurityName = request.SecurityParameters.SecurityName,
                    EngineId = EngineId,
                    EngineBoots = 1,
                    EngineTime = 1,
                    AuthParams = Memory<byte>.Empty,
                    PrivParams = Memory<byte>.Empty
                },
                Scope = new Scope { ContextEngineId = EngineId, ContextName = string.Empty, Pdu = pdu }
            }.Encode();
        }

        [Fact]
        public async Task TimeIsSynchronizedOnce()
        {
            using var transport = new MockTransport();
            transport.ResponseBuilder = r => AnswerV3(r, transport.SendCount == 2);
            var result = await Messenger.GetV3Async(Dummy, "alice", Query(), transport);
            Assert.Equal("value", Assert.Single(result).Data.ToString());
            Assert.Equal(3, transport.SendCount);
        }

        [Fact]
        public async Task EndlessNotInTimeWindowReportsFail()
        {
            using var transport = new MockTransport();

            // The limit keeps a regression from running forever.
            transport.ResponseBuilder = r => AnswerV3(r, transport.SendCount < 50);
            await Assert.ThrowsAsync<SnmpMessageProcessingException>(() => Messenger.GetV3Async(Dummy, "alice", Query(), transport));
            Assert.Equal(3, transport.SendCount);
        }

        [Fact]
        public async Task BulkWalkV3StopsWhenOidDoesNotIncrease()
        {
            using var transport = new MockTransport();
            transport.ResponseBuilder = r => transport.SendCount < 50 ? AnswerV3(r, false) : throw new InvalidOperationException("endless walk");
            var list = new List<Variable>();
            await Messenger.BulkWalkV3Async(Dummy, "alice", new DefaultPrivacyProvider(), new ObjectIdentifier("1.3.6.1.2.1.1"), list, 10, WalkMode.WithinSubtree, string.Empty, transport);
            Assert.Equal(3, transport.SendCount);
        }
    }
}
