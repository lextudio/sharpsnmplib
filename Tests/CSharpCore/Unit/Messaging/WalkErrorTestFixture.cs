using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;

namespace Lextm.SharpSnmpLib.Unit.Messaging
{
    public class WalkErrorTestFixture
    {
        // Answers every GET NEXT with tooBig and an OID inside the walked subtree, so a walk
        // that ignores the error status never ends (#697).
        private static async Task RunAgentAsync(UdpClient agent)
        {
            try
            {
                while (true)
                {
                    var received = await agent.ReceiveAsync();
                    var request = MessageFactory.ParseMessages(received.Buffer, new UserRegistry())[0];
                    var reply = new ResponseMessage(request.RequestId(), VersionCode.V2, new OctetString("public"), ErrorCode.TooBig, 0, new List<Variable> { new(new ObjectIdentifier("1.3.6.1.2.1.1.1.0")) }).ToBytes();
                    await agent.SendAsync(reply, reply.Length, received.RemoteEndPoint);
                }
            }
            catch (ObjectDisposedException)
            {
            }
            catch (SocketException)
            {
            }
        }

        [Fact]
        public async Task WalkStopsOnAnErrorStatus()
        {
            using var agent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var endpoint = (IPEndPoint)agent.Client.LocalEndPoint!;
            _ = RunAgentAsync(agent);
            var community = new OctetString("public");
            var table = new ObjectIdentifier("1.3.6.1.2.1.1");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            var list = new List<Variable>();
            Assert.Equal(0, await Messenger.WalkAsync(VersionCode.V2, endpoint, community, table, list, WalkMode.WithinSubtree, cts.Token));

            var sync = Task.Run(() => Messenger.Walk(VersionCode.V2, endpoint, community, table, list, 1000, WalkMode.WithinSubtree));
            Assert.Same(sync, await Task.WhenAny(sync, Task.Delay(TimeSpan.FromSeconds(10))));
            Assert.Equal(0, await sync);
            Assert.Empty(list);
        }
    }
}
