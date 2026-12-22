using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;

namespace Lextm.SharpSnmpLib.Unit.Messaging
{
    public class DiscoveryTestFixture
    {
        private static readonly ObjectIdentifier SysDescr = new("1.3.6.1.2.1.1.1.0");

        private static byte[] Answer(byte[] probe, int offset)
        {
            var request = SnmpV2Message.ReadFrom(new AsnReader(probe, AsnEncodingRules.BER));
            return new SnmpV2Message
            {
                Community = request.Community,
                Scope = new ResponsePdu
                {
                    RequestId = ((Pdu)request.Scope!).RequestId + offset,
                    VariableBindings = new VarBindList(new Variable(SysDescr, new OctetString("agent")))
                }
            }.Encode();
        }

        private static byte[] Report(byte[] probe, int offset)
        {
            var request = SnmpV3Message.ReadFrom(new AsnReader(probe, AsnEncodingRules.BER));
            return new SnmpV3Message
            {
                Header = new HeaderData { MsgId = request.Header.MsgId + offset, MsgMaxSize = 65507, MsgFlags = MsgFlag.NoAuthNoPriv, MsgSecurityModel = SecurityModel.Usm },
                SecurityParameters = new UsmSecurityParameters
                {
                    SecurityName = OctetString.Empty,
                    EngineId = new byte[] { 0x80, 0, 0x1F, 0x88, 4, 1, 2, 3 },
                    AuthParams = Memory<byte>.Empty,
                    PrivParams = Memory<byte>.Empty
                },
                Scope = new Scope
                {
                    ContextEngineId = ReadOnlyMemory<byte>.Empty,
                    ContextName = string.Empty,
                    Pdu = new ReportPdu { RequestId = 0, VariableBindings = new VarBindList(new Variable(Messenger.UnknownEngineId, new Counter32(1))) }
                }
            }.Encode();
        }

        private static UdpClient Agent(params Func<byte[], byte[]>[] answers)
        {
            var agent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    var received = await agent.ReceiveAsync();
                    foreach (var answer in answers)
                    {
                        await agent.SendAsync(answer(received.Buffer), received.RemoteEndPoint);
                    }
                }
            });
            return agent;
        }

        [Fact]
        public async Task DiscovererIgnoresUnrelatedPackets()
        {
            using var agent = Agent(_ => new byte[] { 1, 2, 3 }, p => p, p => Answer(p, 1), p => Answer(p, 0));
            var found = new List<AgentFoundEventArgs>();
            var discoverer = new Discoverer();
            discoverer.AgentFound += (_, e) => found.Add(e);
            await discoverer.DiscoverAsync(VersionCode.V2, (IPEndPoint)agent.Client.LocalEndPoint!, new OctetString("public"), 500);
            Assert.Equal("agent", Assert.Single(found).AgentVar!.Data.ToString());
        }

        [Fact]
        public async Task DiscovererChecksMessageIdOfReports()
        {
            using var agent = Agent(p => Report(p, 1), p => Report(p, 0));
            var found = 0;
            var discoverer = new Discoverer();
            discoverer.AgentFound += (_, _) => found++;
            await discoverer.DiscoverAsync(VersionCode.V3, (IPEndPoint)agent.Client.LocalEndPoint!, OctetString.Empty, 500);
            Assert.Equal(1, found);
        }

        [Fact]
        public async Task DiscovererWorksWithToken()
        {
            using var agent = Agent(p => Answer(p, 0));
            using var source = new CancellationTokenSource(500);
            var found = 0;
            Exception? raised = null;
            var discoverer = new Discoverer();
            discoverer.AgentFound += (_, _) => found++;
            discoverer.ExceptionRaised += (_, e) => raised = e.Exception;
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => discoverer.DiscoverAsync(VersionCode.V2, (IPEndPoint)agent.Client.LocalEndPoint!, new OctetString("public"), source.Token));
            Assert.Null(raised);
            Assert.Equal(1, found);
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(1, false)]
        public async Task DiscoveryChecksMessageId(int offset, bool accepted)
        {
            using var agent = Agent(p => Report(p, offset));
            using var source = new CancellationTokenSource(5000);
            var exception = await Record.ExceptionAsync(() => Messenger.GetNextDiscovery(SnmpType.GetRequestPdu).GetResponseAsync((IPEndPoint)agent.Client.LocalEndPoint!, source.Token));
            Assert.Equal(accepted, exception == null);
            Assert.True(accepted || exception is SnmpException);
        }

        [Fact]
        public async Task MessengerChecksMessageIdOfDiscovery()
        {
            using var agent = Agent(p => Report(p, 1));
            var exception = await Assert.ThrowsAsync<SnmpMessageProcessingException>(() => Messenger.GetV3Async(
                (IPEndPoint)agent.Client.LocalEndPoint!,
                "alice",
                new DefaultPrivacyProvider(new SHA1AuthenticationProvider(new OctetString("authpassphrase"))),
                new List<Variable> { new(SysDescr) }));
            Assert.Contains("discovery", exception.Message);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task TimedOutDiscoveryStopsReceiving(bool useTimeout)
        {
            var transport = new SilentTransport();
            var endpoint = new IPEndPoint(IPAddress.Loopback, 161);
            var discovery = Messenger.GetNextDiscovery(SnmpType.GetRequestPdu);
            if (useTimeout)
            {
                Assert.Throws<Lextm.SharpSnmpLib.Messaging.TimeoutException>(() => discovery.GetResponse(50, endpoint, transport));
                Assert.True(transport.Canceled);
                return;
            }

            // Each socket that stays open keeps its port, so all ports can be bound again only if all are closed.
            using var silent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var ports = new List<int>();
            for (var i = 0; i < 20; i++)
            {
                using var source = new CancellationTokenSource(20);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => discovery.GetResponseAsync((IPEndPoint)silent.Client.LocalEndPoint!, source.Token));
                var received = await silent.ReceiveAsync();
                ports.Add(received.RemoteEndPoint.Port);
            }

            foreach (var port in ports.Distinct())
            {
                using var client = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                client.Bind(new IPEndPoint(IPAddress.Any, port));
            }
        }

        private sealed class SilentTransport : ISnmpTransport
        {
            public bool Canceled { get; private set; }

            public ValueTask<int> SendAsync(ReadOnlyMemory<byte> message, IPEndPoint targetEndPoint, CancellationToken cancellationToken = default) => new(message.Length);

            public async ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(IPEndPoint targetEndPoint, CancellationToken cancellationToken)
            {
                try
                {
                    await Task.Delay(5000, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Canceled = true;
                    throw;
                }

                return ReadOnlyMemory<byte>.Empty;
            }

            public void Dispose()
            {
            }
        }

        // Accepts connections one after another, and answers each request with the bytes of the callback, in small pieces.
        private static TcpListener TcpAgent(Func<int, byte[], byte[]> answer)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            _ = Task.Run(async () =>
            {
                var count = 0;
                while (true)
                {
                    using var client = await listener.AcceptTcpClientAsync();
                    client.NoDelay = true;
                    var stream = client.GetStream();
                    var buffer = new byte[2000];
                    try
                    {
                        int length;
                        while ((length = await stream.ReadAsync(buffer)) > 0)
                        {
                            foreach (var piece in answer(count++, buffer[..length]).Chunk(700))
                            {
                                await stream.WriteAsync(piece);
                                await Task.Delay(1);
                            }
                        }
                    }
                    catch (IOException)
                    {
                        // The client closed the connection.
                    }
                }
            });
            return listener;
        }

        [Theory]
        [InlineData(5)]
        [InlineData(200)]
        [InlineData(3000)]
        [InlineData(60000)]
        public async Task TcpMessagesHaveNoExtraFraming(int size)
        {
            var first = new byte[1];
            var listener = TcpAgent((_, request) =>
            {
                first[0] = request[0];
                var parsed = SnmpV2Message.ReadFrom(new AsnReader(request, AsnEncodingRules.BER));
                return new SnmpV2Message
                {
                    Community = parsed.Community,
                    Scope = new ResponsePdu
                    {
                        RequestId = ((Pdu)parsed.Scope!).RequestId,
                        VariableBindings = new VarBindList(new Variable(SysDescr, new OctetString(new byte[size])))
                    }
                }.Encode();
            });
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            using var transport = new BasicTcpTransport(endpoint);
            for (var i = 0; i < 2; i++)
            {
                var result = await Messenger.GetAsync(VersionCode.V2, endpoint, new OctetString("public"), new List<Variable> { new(SysDescr) }, transport);
                Assert.Equal(size, ((OctetString)Assert.Single(result).Data).GetRaw().Length);
            }

            Assert.Equal(0x30, first[0]);
            listener.Stop();
        }

        [Theory]
        [InlineData("0202")]
        [InlineData("3080")]
        [InlineData("30847FFFFFFF")]
        [InlineData("3084FFFFFFFF")]
        [InlineData("3085")]
        public async Task TcpRejectsInvalidMessages(string hex)
        {
            var listener = TcpAgent((_, _) => Convert.FromHexString(hex));
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            using var source = new CancellationTokenSource(5000);
            using var transport = new BasicTcpTransport(endpoint);
            await transport.SendAsync(new byte[] { 0x30, 0 }, endpoint, source.Token);
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await transport.ReceiveAsync(endpoint, source.Token));
            listener.Stop();
        }

        [Fact]
        public async Task TcpReconnectsAfterIncompleteMessage()
        {
            var listener = TcpAgent((count, _) => count == 0 ? new byte[] { 0x30, 5, 1 } : new byte[] { 0x30, 1, 7 });
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            using var transport = new BasicTcpTransport(endpoint);
            await transport.SendAsync(new byte[] { 0x30, 0 }, endpoint);
            using (var source = new CancellationTokenSource(200))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.ReceiveAsync(endpoint, source.Token));
            }

            using var limit = new CancellationTokenSource(5000);
            await transport.SendAsync(new byte[] { 0x30, 0 }, endpoint, limit.Token);
            Assert.Equal(new byte[] { 0x30, 1, 7 }, (await transport.ReceiveAsync(endpoint, limit.Token)).ToArray());
            listener.Stop();
        }
    }
}
