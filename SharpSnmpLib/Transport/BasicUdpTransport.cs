using System.Net;
using System.Net.Sockets;

namespace Lextm.SharpSnmpLib.Messaging
{
    /// <summary>
    /// Represents the BasicUdpTransport type.
    /// </summary>
    public class BasicUdpTransport : ISnmpTransport
    {
        private readonly UdpClient _udpClient;

        /// <summary>
        /// Stores udp Client.
        /// </summary>
        public UdpClient UdpClient => _udpClient;

        /// <summary>
        /// Gets listen Endpoint.
        /// </summary>
        public IPEndPoint ListenEndpoint { get; init; }

        private const int MaxUdpSize = 65536;

        /// <summary>
        /// Gets a value indicating whether datagrams from any endpoint are accepted. By default only datagrams from the
        /// target address and port are, and others are ignored. Set it for devices that answer from another address or port.
        /// </summary>
        public bool AcceptAnySource { get; init; }

        /// <summary>
        /// Gets target End Point.
        /// </summary>
        public IPEndPoint TargetEndPoint { get; private set; }

        /// <summary>
        /// Initializes a new instance of BasicUdpTransport.
        /// </summary>
        public BasicUdpTransport(
            IPEndPoint localEndPoint,
            IPEndPoint targetEndPoint
            )
        {
            ListenEndpoint = localEndPoint;
            TargetEndPoint = targetEndPoint;
            _udpClient = new UdpClient(localEndPoint);
        }

        /// <summary>
        /// Initializes a new instance of BasicUdpTransport.
        /// </summary>
        public BasicUdpTransport(IPEndPoint targetEndPoint)
            : this(new IPEndPoint(IPAddress.Any, 0), targetEndPoint)
        {

        }

        /// <summary>
        /// Sends async.
        /// </summary>
        public ValueTask<int> SendAsync(
            ReadOnlyMemory<byte> message,
            IPEndPoint targetEndPoint,
            CancellationToken cancellationToken = default)
        {
            return _udpClient.SendAsync(
                message,
                endPoint: targetEndPoint,
                cancellationToken: cancellationToken);
        }

        /// <summary>
        /// Receives async.
        /// </summary>
        public async ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(
            IPEndPoint targetEndPoint,
            CancellationToken cancellationToken)
        {
            byte[] buffer = GC.AllocateArray<byte>(MaxUdpSize, pinned: true);

            SocketReceiveFromResult received;
            do
            {
                received = await _udpClient.Client.ReceiveFromAsync(
                    buffer.AsMemory(),
                    SocketFlags.None,
                    targetEndPoint,
                    cancellationToken).ConfigureAwait(false);
            }
            while (!AcceptAnySource && !UdpSource.Matches(targetEndPoint, received.RemoteEndPoint));

            var receivedBytes = received.ReceivedBytes;

            return buffer.AsMemory(0, receivedBytes);
        }

        /// <summary>
        /// Closes the underlying UDP socket.
        /// </summary>
        public void Close()
        {
            _udpClient.Close();
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Disposes the underlying UDP client.
        /// </summary>
        /// <param name="disposing">Whether to dispose managed resources.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                _udpClient?.Dispose();
            }
        }

        /// <summary>
        /// Finalizer to ensure resources are released if Dispose is not called.
        /// </summary>
        ~BasicUdpTransport()
        {
            Dispose(false);
        }
    }
}
