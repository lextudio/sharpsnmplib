using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;
using SnmpTimeout = Lextm.SharpSnmpLib.Messaging.TimeoutException;

namespace Lextm.SharpSnmpLib.Tests
{
    /// <summary>
    /// v12 members that used to throw NotImplementedException or ignore cancellation.
    /// </summary>
    public class RuntimeCompatibilityTest
    {
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(8);
        private static readonly OctetString Community = new("public");

        private static List<Variable> Variables() => new() { new(new ObjectIdentifier("1.3.6.1.2.1.1.1.0")) };

        private static GetRequestMessage Request() => new(1234, VersionCode.V2, Community, Variables());

        private static Socket Bind()
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            return socket;
        }

        // Echoes the request back with the PDU tag changed to Response.
        private static async Task Answer(Socket agent)
        {
            var buffer = new byte[1500];
            var received = await agent.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0));
            var reply = buffer.AsSpan(0, received.ReceivedBytes).ToArray();
            reply[Array.IndexOf(reply, (byte)0xA0)] = 0xA2;
            await agent.SendToAsync(reply, SocketFlags.None, received.RemoteEndPoint);
        }

        private static async Task<T> Within<T>(Task<T> task)
        {
            Assert.Same(task, await Task.WhenAny(task, Task.Delay(Limit)));
            return await task;
        }

        [Fact]
        public async Task GetResponseAsync_ReturnsTheReply()
        {
            using var agent = Bind();
            var answering = Answer(agent);
            var response = await Within(Request().GetResponseAsync((IPEndPoint)agent.LocalEndPoint!));
            Assert.Equal(SnmpType.ResponsePdu, response.TypeCode());
            await answering;
        }

        [Fact]
        public async Task GetResponse_ReturnsTheReply()
        {
            using var agent = Bind();
            var answering = Answer(agent);
            var endpoint = (IPEndPoint)agent.LocalEndPoint!;
            var response = await Within(Task.Run(() => Request().GetResponse(5000, endpoint)));
            Assert.Equal(SnmpType.ResponsePdu, response.TypeCode());
            await answering;
        }

        [Fact]
        public async Task GetResponse_TimesOut()
        {
            using var agent = Bind();
            var endpoint = (IPEndPoint)agent.LocalEndPoint!;
            await Assert.ThrowsAsync<SnmpTimeout>(() => Within(Task.Run(() => Request().GetResponse(300, endpoint))));
            await Assert.ThrowsAsync<SnmpTimeout>(() => Within(Task.Run(() => Request().GetResponse(300, endpoint, new UserRegistry()))));
        }

        [Fact]
        public async Task CancellationTokens_StopPendingRequests()
        {
            using var agent = Bind();
            var endpoint = (IPEndPoint)agent.LocalEndPoint!;
            var calls = new Func<CancellationToken, Task>[]
            {
                token => Request().GetResponseAsync(endpoint, token),
                token => Request().GetResponseAsync(endpoint, new UserRegistry(), token),
                token => Messenger.GetAsync(VersionCode.V2, endpoint, Community, Variables(), token),
                token => Messenger.SetAsync(VersionCode.V2, endpoint, Community, Variables(), token),
            };
            foreach (var call in calls)
            {
                using var source = new CancellationTokenSource(300);
                var task = call(source.Token);
                Assert.Same(task, await Task.WhenAny(task, Task.Delay(Limit)));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            }
        }

        [Fact]
        public async Task TrapOverloadsWithToken_Send()
        {
            using var sink = Bind();
            var endpoint = (IPEndPoint)sink.LocalEndPoint!;
            var buffer = new byte[1500];
            await Messenger.SendTrapV1Async(endpoint, IPAddress.Loopback, Community, new ObjectIdentifier("1.3.6.1.4.1.1"), GenericCode.ColdStart, 0, 1, Variables(), CancellationToken.None);
            Assert.True(sink.Receive(buffer) > 0);
            await Messenger.SendTrapV2Async(1, VersionCode.V2, endpoint, Community, new ObjectIdentifier("1.3.6.1.4.1.1"), 1, Variables(), CancellationToken.None);
            Assert.True(sink.Receive(buffer) > 0);
        }

        private static byte[] Encode(ISnmpData data)
        {
            var writer = new AsnWriter(AsnEncodingRules.BER);
            data.WriteTo(writer);
            return writer.Encode();
        }

        [Fact]
        public void Sequence_HoldsAndEncodesItems()
        {
            var sequence = new Sequence((byte[]?)null, new Integer32(1), null, new OctetString("a"));
            Assert.Equal(2, sequence.Length);
            Assert.Equal(new Integer32(1), sequence[0]);
            Assert.Equal(new byte[] { 0x30, 0x06, 0x02, 0x01, 0x01, 0x04, 0x01, 0x61 }, Encode(sequence));
            Assert.Equal(Encode(sequence), Encode(new Sequence(new List<ISnmpData> { new Integer32(1), new OctetString("a") })));
            Assert.StartsWith("SNMP SEQUENCE: ", sequence.ToString());
        }

        [Fact]
        public void Header_RoundTrips()
        {
            var header = new Header(new Integer32(7), new Integer32(1500), Levels.Authentication | Levels.Reportable);
            var parsed = new Header(header.ToSequence());
            Assert.Equal(7, parsed.MessageId);
            Assert.Equal(1500, parsed.MaxSize);
            Assert.Equal(header.SecurityLevel, parsed.SecurityLevel);
            Assert.Contains("messageId: 7", header.ToString());
            Assert.Null(header.GetData(VersionCode.V2));
        }

        [Fact]
        public void TrapV1Pdu_Encodes()
        {
            var pdu = new TrapV1Pdu(new ObjectIdentifier("1.3.6.1.4.1.1"), new IP("127.0.0.1"), new Integer32(0), new Integer32(0), new TimeTicks(1), Variables());
            Assert.Equal(0xA4, Encode(pdu)[0]);
        }

        [Fact]
        public void IP_ParsesDottedText()
        {
            Assert.Equal(new byte[] { 192, 0, 2, 1 }, new IP("192.0.2.1").GetRaw());
            Assert.Throws<FormatException>(() => new IP("not an address"));
            Assert.Throws<ArgumentException>(() => new IP("::1"));
        }

        [Fact]
        public void LegacyMembers_DoNotThrow()
        {
            var privacy = new DefaultPrivacyProvider();
            Assert.Equal(0, privacy.PrivacyParametersLength + privacy.EngineBoots + privacy.EngineTime);
            Assert.Contains("GET request PDU", new GetRequestPdu().ToString());
            Assert.Contains("GET NEXT request PDU", new GetNextRequestPdu().ToString());
            Assert.Contains("GET BULK request PDU", new GetBulkRequestPdu().ToString());
            Assert.Contains("INFORM request PDU", new InformRequestPdu().ToString());
        }
    }
}
