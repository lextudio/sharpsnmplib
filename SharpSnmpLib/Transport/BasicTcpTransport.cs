// Basic TCP transport for SNMP over TCP (RFC 3430).
// Copyright (C) 2026 LeXtudio Inc.
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this
// software and associated documentation files (the "Software"), to deal in the Software
// without restriction, including without limitation the rights to use, copy, modify, merge,
// publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
// to whom the Software is furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all copies or
// substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
// INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
// PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
// FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
// DEALINGS IN THE SOFTWARE.

using System.Net;
using System.Net.Sockets;

namespace Lextm.SharpSnmpLib.Messaging;

/// <summary>
/// SNMP-over-TCP client transport as defined in RFC 3430.
/// </summary>
/// <remarks>
/// <para>
/// Messages follow each other on the connection without extra framing, because their BER encoding already has the length.
/// The connection is established lazily on the first <see cref="SendAsync"/> call and
/// reused for subsequent operations.
/// </para>
/// <para>
/// This is an <b>experimental</b> implementation. It is suitable for simple
/// request/response workflows (GET, SET, WALK) against TCP-capable SNMP agents.
/// </para>
/// </remarks>
public class BasicTcpTransport : ISnmpTransport
{
    private readonly IPEndPoint _target;
    private Socket? _socket;
    private NetworkStream? _stream;
    private bool _disposed;

    /// <summary>
    /// Maximum SNMP message size (same as UDP maximum for consistency).
    /// </summary>
    private const int MaxMessageSize = 65535;

    /// <summary>
    /// Initializes a new instance of <see cref="BasicTcpTransport"/>.
    /// </summary>
    /// <param name="targetEndPoint">The remote SNMP agent endpoint to connect to.</param>
    public BasicTcpTransport(IPEndPoint targetEndPoint)
    {
        _target = targetEndPoint ?? throw new ArgumentNullException(nameof(targetEndPoint));
    }

    /// <summary>
    /// Gets the target endpoint.
    /// </summary>
    public IPEndPoint TargetEndPoint => _target;

    /// <summary>
    /// Sends an SNMP message.
    /// Establishes the TCP connection on first call.
    /// </summary>
    public async ValueTask<int> SendAsync(
        ReadOnlyMemory<byte> message,
        IPEndPoint targetEndPoint,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await _stream!.WriteAsync(message, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Part of the message may be sent, so the connection cannot be used for another one.
            Close();
            throw;
        }

        return message.Length;
    }

    /// <summary>
    /// Receives an SNMP response. The connection is closed when this fails or is canceled.
    /// </summary>
    public async ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(
        IPEndPoint targetEndPoint,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_stream == null)
        {
            throw new InvalidOperationException("Not connected. Call SendAsync first.");
        }

        try
        {
            return await ReadMessageAsync(_stream, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // The rest of the message, or a late response, would be taken for the next response.
            Close();
            throw;
        }
    }

    private static async Task<byte[]> ReadMessageAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        // A BER sequence: tag, length (one byte below 0x80, otherwise the number of length bytes that follow), content.
        var header = new byte[6];
        await stream.ReadExactlyAsync(header.AsMemory(0, 2), cancellationToken).ConfigureAwait(false);
        var headerLength = 2;
        long contentLength = header[1];
        if (header[0] == 0x30 && header[1] > 0x80 && header[1] <= 0x84)
        {
            var lengthBytes = header[1] & 0x7F;
            await stream.ReadExactlyAsync(header.AsMemory(2, lengthBytes), cancellationToken).ConfigureAwait(false);
            headerLength += lengthBytes;
            contentLength = 0;
            foreach (var value in header.AsSpan(2, lengthBytes))
            {
                contentLength = (contentLength << 8) | value;
            }
        }
        else if (header[0] != 0x30 || header[1] >= 0x80)
        {
            throw new InvalidOperationException("The remote endpoint did not send an SNMP message.");
        }

        if (headerLength + contentLength > MaxMessageSize)
        {
            throw new InvalidOperationException($"The SNMP message is too long: {headerLength + contentLength}. Maximum: {MaxMessageSize}.");
        }

        var message = new byte[headerLength + (int)contentLength];
        header.AsSpan(0, headerLength).CopyTo(message);
        await stream.ReadExactlyAsync(message.AsMemory(headerLength), cancellationToken).ConfigureAwait(false);
        return message;
    }

    /// <summary>
    /// Closes the TCP connection.
    /// </summary>
    public void Close()
    {
        _stream?.Dispose();
        _stream = null;
        _socket?.Close();
        _socket = null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Disposes managed resources.
    /// </summary>
    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        if (disposing)
        {
            Close();
        }

        _disposed = true;
    }

    /// <summary>
    /// Finalizer.
    /// </summary>
    ~BasicTcpTransport()
    {
        Dispose(false);
    }

    private async ValueTask EnsureConnectedAsync(CancellationToken ct)
    {
        if (_socket != null && _socket.Connected)
        {
            return;
        }

        // Clean up any previous failed connection.
        Close();

        _socket = new Socket(_target.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        _socket.NoDelay = true; // Disable Nagle for low-latency SNMP request/response

        await _socket.ConnectAsync(_target, ct).ConfigureAwait(false);
        _stream = new NetworkStream(_socket, ownsSocket: false);
    }
}
