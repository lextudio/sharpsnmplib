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
        // that ignores the error status never ends (#697). It runs on its own thread so that
        // a busy test scheduler or thread pool cannot delay the replies.
        private static void RunAgent(UdpClient agent, ManualResetEventSlim stop)
        {
            // Polls instead of blocking, because closing a socket under a blocked Receive can
            // hang on macOS.
            while (!stop.IsSet)
            {
                if (!agent.Client.Poll(50000, SelectMode.SelectRead))
                {
                    continue;
                }

                var sender = new IPEndPoint(IPAddress.Any, 0);
                var data = agent.Receive(ref sender);
                var request = MessageFactory.ParseMessages(data, new UserRegistry())[0];
                var variables = new List<Variable> { new Variable(new ObjectIdentifier("1.3.6.1.2.1.1.1.0")) };
                var reply = new ResponseMessage(request.RequestId(), VersionCode.V2, new OctetString("public"), ErrorCode.TooBig, 0, variables).ToBytes();
                agent.Send(reply, reply.Length, sender);
            }
        }

        private static async Task AssertEndsWithNothing(Task<int> walk)
        {
            Assert.Same(walk, await Task.WhenAny(walk, Task.Delay(TimeSpan.FromSeconds(30))));
            Assert.Equal(0, await walk);
        }

        [Fact]
        public async Task WalkStopsOnAnErrorStatus()
        {
            using (var stop = new ManualResetEventSlim())
            using (var agent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                var endpoint = (IPEndPoint)agent.Client.LocalEndPoint;
                var server = new Thread(() => RunAgent(agent, stop)) { IsBackground = true };
                server.Start();
                try
                {
                    var community = new OctetString("public");
                    var table = new ObjectIdentifier("1.3.6.1.2.1.1");
                    var list = new List<Variable>();

                    await AssertEndsWithNothing(Task.Run(() => Messenger.Walk(VersionCode.V2, endpoint, community, table, list, 10000, WalkMode.WithinSubtree)));
                    await AssertEndsWithNothing(Messenger.WalkAsync(VersionCode.V2, endpoint, community, table, list, WalkMode.WithinSubtree));
#if NET6_0_OR_GREATER
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                    {
                        await AssertEndsWithNothing(Messenger.WalkAsync(VersionCode.V2, endpoint, community, table, list, WalkMode.WithinSubtree, cts.Token));
                    }
#endif
                    Assert.Empty(list);
                }
                finally
                {
                    stop.Set();
                    Assert.True(server.Join(TimeSpan.FromSeconds(10)), "The agent thread did not stop.");
                }
            }
        }
    }
}
