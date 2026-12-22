using System.Formats.Asn1;
using System.Net;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Lextm.SharpSnmpLib.Test;
using Xunit;

namespace Lextm.SharpSnmpLib.Unit.Messaging
{
    public class AgentErrorTestFixture
    {
        private static readonly ObjectIdentifier SysName = new("1.3.6.1.2.1.1.5.0");
        private static readonly ObjectIdentifier System = new("1.3.6.1.2.1.1");
        private static readonly byte[] EngineId = { 0x80, 0x00, 0x1F, 0x88, 0x04, 0x01, 0x02, 0x03, 0x04 };
        private static readonly IPEndPoint Endpoint = new(IPAddress.Loopback, 161);
        private static readonly OctetString Public = new("public");

        private static IPrivacyProvider Privacy() => new DefaultPrivacyProvider(new SHA1AuthenticationProvider(new OctetString("authpassphrase")));

        private static ResponsePdu Pdu(int requestId, int status, int index) => new()
        {
            RequestId = requestId,
            ErrorStatus = status,
            ErrorIndex = index,
            VariableBindings = new VarBindList(new Variable(SysName, new OctetString("value")))
        };

        private static byte[] Answer(byte[] bytes, int status, int index)
        {
            var sequence = new AsnReader(bytes, AsnEncodingRules.BER).ReadSequence();
            Assert.True(sequence.TryReadInt32(out var version));
            var reader = new AsnReader(bytes, AsnEncodingRules.BER);
            if (version == (int)VersionCode.V1)
            {
                var v1 = SnmpV1Message.ReadFrom(reader);
                return new SnmpV1Message { Community = v1.Community, Scope = Pdu(v1.Scope!.Pdu.RequestId.Value, status, index) }.Encode();
            }

            if (version == (int)VersionCode.V2)
            {
                var v2 = SnmpV2Message.ReadFrom(reader);
                return new SnmpV2Message { Community = v2.Community, Scope = Pdu(v2.Scope!.Pdu.RequestId.Value, status, index) }.Encode();
            }

            var request = SnmpV3Message.ReadFrom(reader);
            var discovery = request.SecurityParameters.EngineId.IsEmpty;
            var response = new SnmpV3Message
            {
                Header = new HeaderData { MsgId = request.Header.MsgId, MsgMaxSize = 65507, MsgFlags = discovery ? MsgFlag.NoAuthNoPriv : MsgFlag.Auth, MsgSecurityModel = SecurityModel.Usm },
                SecurityParameters = new UsmSecurityParameters
                {
                    SecurityName = request.SecurityParameters.SecurityName,
                    EngineId = EngineId,
                    EngineBoots = 1,
                    EngineTime = 1,
                    AuthParams = discovery ? Memory<byte>.Empty : new byte[12],
                    PrivParams = Memory<byte>.Empty
                },
                Scope = new Scope
                {
                    ContextEngineId = EngineId,
                    ContextName = string.Empty,
                    Pdu = discovery
                        ? new ReportPdu { RequestId = 0, VariableBindings = new VarBindList(new Variable(Messenger.UnknownEngineId, new Counter32(1))) }
                        : Pdu(request.Scope!.Pdu.RequestId.Value, status, index)
                }
            };
            if (!discovery)
            {
                Privacy().AuthenticationProvider.AuthenticateOutgoingMsg(response, new byte[12]);
            }

            return response.Encode();
        }

        private static Task Run(string operation, VersionCode version, ISnmpTransport transport)
        {
            var variables = new List<Variable> { new(SysName, new OctetString("value")) };
            var list = new List<Variable>();
            return (operation, version) switch
            {
                ("get", VersionCode.V3) => Messenger.GetV3Async(Endpoint, "alice", Privacy(), variables, string.Empty, transport),
                ("get", _) => Messenger.GetAsync(version, Endpoint, Public, variables, transport),
                ("set", VersionCode.V3) => Messenger.SetV3Async(Endpoint, "alice", Privacy(), variables, string.Empty, transport),
                ("set", _) => Messenger.SetAsync(version, Endpoint, Public, variables, transport),
                ("bulk", VersionCode.V3) => Messenger.BulkWalkV3Async(Endpoint, "alice", Privacy(), System, list, 10, WalkMode.WithinSubtree, string.Empty, transport),
                ("bulk", _) => Messenger.BulkWalkAsync(version, Endpoint, Public, OctetString.Empty, System, list, 10, WalkMode.WithinSubtree, transport),
                ("inform", VersionCode.V3) => Messenger.SendInformV3Async(Endpoint, "alice", Privacy(), System, 1, variables, string.Empty, transport),
                _ => Messenger.SendInformAsync(1, version, Endpoint, Public, OctetString.Empty, System, 1, variables, transport)
            };
        }

        public static TheoryData<string, VersionCode> Operations() => new()
        {
            { "get", VersionCode.V1 },
            { "get", VersionCode.V2 },
            { "get", VersionCode.V3 },
            { "set", VersionCode.V1 },
            { "set", VersionCode.V2 },
            { "set", VersionCode.V3 },
            { "bulk", VersionCode.V2 },
            { "bulk", VersionCode.V3 },
            { "inform", VersionCode.V2 },
            { "inform", VersionCode.V3 }
        };

        [Theory]
        [MemberData(nameof(Operations))]
        public async Task ErrorOfAgentIsThrown(string operation, VersionCode version)
        {
            using var transport = new MockTransport { ResponseBuilder = r => Answer(r, (int)ErrorCode.NotWritable, 1) };
            var exception = await Assert.ThrowsAsync<ErrorException>(() => Run(operation, version, transport));
            Assert.Equal(IPAddress.Loopback, exception.Agent);
            Assert.Equal((int)ErrorCode.NotWritable, exception.Body!.Scope!.Pdu.ErrorStatus.Value);
            Assert.Equal(version, exception.Body.ProtocolVersion);
            Assert.NotEmpty(exception.Body.ToBytes());
            Assert.Contains("NotWritable. Index: 1. Errored Object ID: 1.3.6.1.2.1.1.5.0", exception.ToString());
        }

        [Theory]
        [MemberData(nameof(Operations))]
        public async Task SuccessIsNotAnError(string operation, VersionCode version)
        {
            using var transport = new MockTransport { ResponseBuilder = r => Answer(r, 0, 0) };
            await Run(operation, version, transport);
        }

        [Theory]
        [InlineData(99, 1)]
        [InlineData(-1, -5)]
        [InlineData(2, 50)]
        [InlineData(2, int.MinValue)]
        public async Task InvalidErrorValuesCanBeLogged(int status, int index)
        {
            using var transport = new MockTransport { ResponseBuilder = r => Answer(r, status, index) };
            var exception = await Assert.ThrowsAsync<ErrorException>(() => Run("set", VersionCode.V2, transport));
            Assert.Contains("error in response", exception.ToString());
        }
    }
}
