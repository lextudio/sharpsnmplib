using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;

#pragma warning disable 1591
namespace Lextm.SharpSnmpLib.Unit.Messaging
{
    public class DiscovererTestFixture
    {
        private static UdpClient Agent(bool withVariable)
        {
            var agent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    var received = await agent.ReceiveAsync();
                    var id = MessageFactory.ParseMessages(received.Buffer, new UserRegistry())[0].RequestId();
                    var variables = withVariable ? new List<Variable> { new(new ObjectIdentifier("1.3.6.1.2.1.1.1.0"), new OctetString("agent")) } : new List<Variable>();
                    var answer = new ResponseMessage(id, VersionCode.V2, new OctetString("public"), ErrorCode.NoError, 0, variables).ToBytes();
                    foreach (var bytes in new[] { new byte[] { 1, 2, 3 }, new byte[] { 0x30, 0 }, answer })
                    {
                        await agent.SendAsync(bytes, bytes.Length, received.RemoteEndPoint);
                    }
                }
            });
            return agent;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task MalformedPacketsDoNotEndDiscovery(bool withVariable)
        {
            using var agent = Agent(withVariable);
            var found = 0;
            var discoverer = new Discoverer();
            discoverer.AgentFound += (_, e) =>
            {
                Assert.Equal(withVariable, e.Variable != null);
                Interlocked.Increment(ref found);
            };
            for (var round = 1; round <= 2; round++)
            {
                await discoverer.DiscoverAsync(VersionCode.V2, (IPEndPoint)agent.Client.LocalEndPoint, new OctetString("public"), 500);
                Assert.Equal(round, found);
            }
        }

#if NET6_0_OR_GREATER
        [Fact]
        public async Task DiscovererCanBeUsedAgainAfterCancellation()
        {
            using var agent = Agent(true);
            var found = 0;
            var discoverer = new Discoverer();
            discoverer.AgentFound += (_, _) => Interlocked.Increment(ref found);
            for (var round = 1; round <= 2; round++)
            {
                using var source = new CancellationTokenSource(500);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => discoverer.DiscoverAsync(VersionCode.V2, (IPEndPoint)agent.Client.LocalEndPoint, new OctetString("public"), source.Token));
                Assert.Equal(round, found);
            }
        }
#endif
    }
}
#pragma warning restore 1591
