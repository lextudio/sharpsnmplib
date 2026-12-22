using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Xunit;
using TimeoutException = Lextm.SharpSnmpLib.Messaging.TimeoutException;

#pragma warning disable 1591, 0618
namespace Lextm.SharpSnmpLib.Unit.Messaging
{
    public class ResponseValidationTestFixture
    {
        private const int Timeout = 5000;
        private static readonly OctetString Community = new("public");
        private static readonly OctetString User = new("alice");
        private static readonly OctetString EngineId = new(new byte[] { 0x80, 0x00, 0x1F, 0x88, 0x04, 0x01, 0x02, 0x03, 0x04 });
        private static readonly ObjectIdentifier Table = new("1.3.6.1.2.1.1");
        private static readonly ObjectIdentifier SysName = new("1.3.6.1.2.1.1.5.0");

        public enum Api
        {
            Sync,
            Async,
            AsyncToken
        }

        private static IPrivacyProvider Authenticated() => new DefaultPrivacyProvider(new SHA1AuthenticationProvider(new OctetString("authpassphrase")));

        private static List<Variable> Values(string value) => new() { new Variable(SysName, new OctetString(value)) };

        // Sends the answers to every request it receives. Strays come from another port.
        private sealed class Agent : IDisposable
        {
            private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            private readonly Socket _other = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            private readonly Thread _thread;
            private volatile bool _stopped;
            private int _count;

            public Agent(Func<byte[], byte[]> answer, Func<byte[], byte[]> stray = null, int strays = 1)
            {
                _socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                _other.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                _socket.ReceiveTimeout = 100;
                _thread = new Thread(() =>
                {
                    var buffer = new byte[65535];
                    while (!_stopped)
                    {
                        EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        int length;
                        try
                        {
                            length = _socket.ReceiveFrom(buffer, ref remote);
                        }
                        catch (SocketException)
                        {
                            continue;
                        }

                        Interlocked.Increment(ref _count);
                        var request = new byte[length];
                        Array.Copy(buffer, request, length);
                        for (var i = 0; stray != null && i < strays && !_stopped; i++)
                        {
                            _other.SendTo(stray(request), remote);
                            if (strays > 1)
                            {
                                Thread.Sleep(50);
                            }
                        }

                        if (answer != null)
                        {
                            _socket.SendTo(answer(request), remote);
                        }
                    }
                }) { IsBackground = true };
                _thread.Start();
            }

            public IPEndPoint EndPoint => (IPEndPoint)_socket.LocalEndPoint;

            public int Count => _count;

            public void Dispose()
            {
                _stopped = true;
                _thread.Join();
                _socket.Dispose();
                _other.Dispose();
            }
        }

        private static async Task<ISnmpMessage> Exchange(Api api, ISnmpMessage request, IPEndPoint endpoint, UserRegistry registry = null)
        {
            switch (api)
            {
                case Api.Sync:
                    return registry == null ? request.GetResponse(Timeout, endpoint) : request.GetResponse(Timeout, endpoint, registry);
#if NET6_0_OR_GREATER
                case Api.AsyncToken:
                    using (var source = new CancellationTokenSource(Timeout))
                    {
                        return registry == null
                            ? await request.GetResponseAsync(endpoint, source.Token)
                            : await request.GetResponseAsync(endpoint, registry, source.Token);
                    }
#endif
                default:
                    var task = registry == null ? request.GetResponseAsync(endpoint) : request.GetResponseAsync(endpoint, registry);
                    Assert.Same(task, await Task.WhenAny(task, Task.Delay(Timeout)));
                    return await task;
            }
        }

        private static byte[] Answer(byte[] bytes, VersionCode version, string community, string value)
        {
            var request = MessageFactory.ParseMessages(bytes, new UserRegistry())[0];
            return new ResponseMessage(request.RequestId(), version, new OctetString(community), ErrorCode.NoError, 0, Values(value)).ToBytes();
        }

        private static SecurityParameters Parameters(string user, OctetString digest)
            => new(EngineId, new Integer32(1), new Integer32(1), new OctetString(user), digest, OctetString.Empty);

        private static ReportMessage Report(int messageId, ObjectIdentifier id)
            => new(
                VersionCode.V3,
                new Header(new Integer32(messageId), new Integer32(65507), 0),
                Parameters(string.Empty, OctetString.Empty),
                new Scope(EngineId, OctetString.Empty, new ReportPdu(1, ErrorCode.NoError, 0, new List<Variable> { new(id, new Counter32(1)) })),
                DefaultPrivacyProvider.DefaultPair,
                null);

        private static GetRequestMessage RequestV3(IPrivacyProvider privacy)
            => new(VersionCode.V3, 100, 200, User, OctetString.Empty, new List<Variable> { new(SysName) }, privacy, 65507, Report(1, Messenger.UnknownEngineId));

        private static byte[] AnswerV3(Levels level, string user, bool valid, ISnmpPdu pdu = null)
        {
            var privacy = Authenticated();
            var digest = (level & Levels.Authentication) == 0 ? OctetString.Empty : privacy.AuthenticationProvider.CleanDigest;
            return new ResponseMessage(
                VersionCode.V3,
                new Header(new Integer32(100), new Integer32(65507), level),
                Parameters(user, digest),
                new Scope(EngineId, OctetString.Empty, pdu ?? new ResponsePdu(200, ErrorCode.NoError, 0, Values("value"))),
                valid ? privacy : DefaultPrivacyProvider.DefaultPair,
                valid,
                null).ToBytes();
        }

        [Theory]
        [InlineData(Api.Sync)]
        [InlineData(Api.Async)]
        [InlineData(Api.AsyncToken)]
        public async Task DatagramsFromOtherSourcesAreIgnored(Api api)
        {
            using var agent = new Agent(r => Answer(r, VersionCode.V2, "public", "genuine"), r => Answer(r, VersionCode.V2, "public", "forged"));
            var request = new GetRequestMessage(1234, VersionCode.V2, Community, new List<Variable> { new(SysName) });
            var response = await Exchange(api, request, agent.EndPoint);
            Assert.Equal("genuine", response.Pdu().Variables[0].Data.ToString());
        }

        [Fact]
        public void DatagramsFromOtherSourcesDoNotExtendTheTimeout()
        {
            using var agent = new Agent(null, r => Answer(r, VersionCode.V2, "public", "forged"), 60);
            var request = new GetRequestMessage(1234, VersionCode.V2, Community, new List<Variable> { new(SysName) });
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.Throws<TimeoutException>(() => request.GetResponse(500, agent.EndPoint));
            Assert.InRange(watch.ElapsedMilliseconds, 400, 2000);
        }

        [Fact]
        public async Task AnySourceCanBeAccepted()
        {
            using var agent = new Agent(null, r => Answer(r, VersionCode.V2, "public", "value"));
            var request = new GetRequestMessage(1234, VersionCode.V2, Community, new List<Variable> { new(SysName) });
            Messenger.AcceptAnySource = true;
            try
            {
                Assert.Equal(SnmpType.ResponsePdu, (await Exchange(Api.Sync, request, agent.EndPoint)).TypeCode());
            }
            finally
            {
                Messenger.AcceptAnySource = false;
            }
        }

        [Theory]
        [InlineData("127.0.0.1", 161, "127.0.0.1", 161, true)]
        [InlineData("127.0.0.1", 161, "127.0.0.1", 162, false)]
        [InlineData("127.0.0.1", 161, "127.0.0.2", 161, false)]
        [InlineData("127.0.0.1", 161, "::ffff:127.0.0.1", 161, true)]
        [InlineData("fe80::1", 161, "fe80::1%4", 161, true)]
        [InlineData("fe80::1", 161, "fe80::2%4", 161, false)]
        [InlineData("255.255.255.255", 161, "10.0.0.1", 161, true)]
        [InlineData("224.0.0.1", 161, "10.0.0.1", 161, true)]
        public void SourceIsCompared(string target, int targetPort, string source, int sourcePort, bool expected)
        {
            Assert.Equal(expected, ResponseValidator.IsExpectedSource(new IPEndPoint(IPAddress.Parse(target), targetPort), new IPEndPoint(IPAddress.Parse(source), sourcePort)));
        }

        [Theory]
        [InlineData(Api.Sync, VersionCode.V2, "other")]
        [InlineData(Api.Async, VersionCode.V2, "other")]
        [InlineData(Api.AsyncToken, VersionCode.V2, "other")]
        [InlineData(Api.Sync, VersionCode.V1, "public")]
        public async Task OtherCommunityOrVersionIsRejected(Api api, VersionCode version, string community)
        {
            using var agent = new Agent(r => Answer(r, version, community, "forged"));
            var request = new GetRequestMessage(1234, VersionCode.V2, Community, new List<Variable> { new(SysName) });
            await Assert.ThrowsAsync<ErrorException>(() => Exchange(api, request, agent.EndPoint));
        }

        [Theory]
        [InlineData(Api.Sync)]
        [InlineData(Api.Async)]
        [InlineData(Api.AsyncToken)]
        public async Task AuthenticatedResponseIsAccepted(Api api)
        {
            using var agent = new Agent(r => AnswerV3(Levels.Authentication, "alice", true));
            var response = await Exchange(api, RequestV3(Authenticated()), agent.EndPoint);
            Assert.Equal("value", response.Pdu().Variables[0].Data.ToString());
        }

        [Theory]
        [InlineData(Api.Sync, 0, "alice")]
        [InlineData(Api.Async, 0, "alice")]
        [InlineData(Api.AsyncToken, 0, "alice")]
        [InlineData(Api.Sync, 0, "")]
        [InlineData(Api.Sync, (int)Levels.Authentication, "alice")]
        [InlineData(Api.Async, (int)Levels.Authentication, "alice")]
        [InlineData(Api.AsyncToken, (int)Levels.Authentication, "alice")]
        [InlineData(Api.Sync, (int)Levels.Authentication, "")]
        public async Task ForgedV3ResponseIsRejected(Api api, int level, string user)
        {
            using var agent = new Agent(r => AnswerV3((Levels)level, user, false));
            await Assert.ThrowsAsync<ErrorException>(() => Exchange(api, RequestV3(Authenticated()), agent.EndPoint));
        }

        [Fact]
        public async Task RegistryWithoutAuthenticationIsRejected()
        {
            var registry = new UserRegistry();
            registry.Add(User, DefaultPrivacyProvider.DefaultPair);
            using var agent = new Agent(r => AnswerV3(Levels.Authentication, "alice", false));
            await Assert.ThrowsAsync<ErrorException>(() => Exchange(Api.Sync, RequestV3(Authenticated()), agent.EndPoint, registry));
        }

        [Fact]
        public async Task UnauthenticatedExchangeIsAccepted()
        {
            using var agent = new Agent(r => AnswerV3(0, "alice", false));
            var response = await Exchange(Api.Sync, RequestV3(DefaultPrivacyProvider.DefaultPair), agent.EndPoint);
            Assert.False(response.Parameters.IsInvalid);
        }

        [Fact]
        public async Task UnauthenticatedReportIsAccepted()
        {
            using var agent = new Agent(r => Report(100, Messenger.NotInTimeWindow).ToBytes());
            Assert.IsType<ReportMessage>(await Exchange(Api.Sync, RequestV3(Authenticated()), agent.EndPoint));
        }

        [Theory]
        [InlineData("alice", true, true, false)]
        [InlineData("alice", true, false, true)]
        [InlineData("alice", false, false, true)]
        [InlineData("", true, false, true)]
        public void UnverifiedNotificationIsInvalid(string user, bool registeredWithAuthentication, bool valid, bool invalid)
        {
            var registry = new UserRegistry();
            registry.Add(User, registeredWithAuthentication ? Authenticated() : DefaultPrivacyProvider.DefaultPair);
            var pdu = new TrapV2Pdu(200, new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1"), 1, Values("value"));
            var trap = Assert.Single(MessageFactory.ParseMessages(AnswerV3(Levels.Authentication, user, valid, pdu), registry));
            Assert.Equal(SnmpType.TrapV2Pdu, trap.TypeCode());
            Assert.Equal(invalid, trap.Parameters.IsInvalid);
        }

        [Fact]
        public void DiscoveryIsNotInvalid()
        {
            var message = Assert.Single(MessageFactory.ParseMessages(Messenger.GetNextDiscovery(SnmpType.GetRequestPdu).ToBytes(), new UserRegistry()));
            Assert.False(message.Parameters.IsInvalid);
        }

        [Theory]
        [InlineData(Api.Sync, false)]
        [InlineData(Api.Async, false)]
        [InlineData(Api.AsyncToken, false)]
        [InlineData(Api.Sync, true)]
        [InlineData(Api.Async, true)]
        [InlineData(Api.AsyncToken, true)]
        public async Task WalkStopsWhenOidDoesNotIncrease(Api api, bool bulk)
        {
            Agent agent = null;

            // The malformed answer keeps a regression from running forever.
            using (agent = new Agent(r => agent.Count < 50 ? Answer(r, VersionCode.V2, "public", "value") : new byte[] { 0x30, 0x00 }))
            {
                var list = new List<Variable>();
                var privacy = DefaultPrivacyProvider.DefaultPair;
                var endpoint = agent.EndPoint;
                switch (api)
                {
                    case Api.Sync when bulk:
                        Messenger.BulkWalk(VersionCode.V2, endpoint, Community, OctetString.Empty, Table, list, Timeout, 10, WalkMode.WithinSubtree, null, null);
                        break;
                    case Api.Sync:
                        Messenger.Walk(VersionCode.V2, endpoint, Community, Table, list, Timeout, WalkMode.WithinSubtree);
                        break;
#if NET6_0_OR_GREATER
                    case Api.AsyncToken when bulk:
                        await Messenger.BulkWalkAsync(VersionCode.V2, endpoint, Community, OctetString.Empty, Table, list, 10, WalkMode.WithinSubtree, privacy, null, CancellationToken.None);
                        break;
                    case Api.AsyncToken:
                        await Messenger.WalkAsync(VersionCode.V2, endpoint, Community, Table, list, WalkMode.WithinSubtree, CancellationToken.None);
                        break;
#endif
                    default:
                        await (bulk
                            ? Messenger.BulkWalkAsync(VersionCode.V2, endpoint, Community, OctetString.Empty, Table, list, 10, WalkMode.WithinSubtree, privacy, null)
                            : Messenger.WalkAsync(VersionCode.V2, endpoint, Community, Table, list, WalkMode.WithinSubtree));
                        break;
                }

                Assert.Equal(2, agent.Count);
            }
        }
    }
}
#pragma warning restore 1591, 0618
