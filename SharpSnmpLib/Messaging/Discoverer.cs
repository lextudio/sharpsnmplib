// Discoverer class for SNMP agent discovery.
// Copyright (C) 2008-2018 Malcolm Crowe, Lex Li, and other contributors.
// Copyright (C) 2018-2026 LeXtudio Inc.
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

using System.Buffers;
using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Security;
using Lextm.SharpSnmpLib.Messaging;

namespace Lextm.SharpSnmpLib.Messaging;

/// <summary>
/// Represents the AgentFoundEventArgs type.
/// </summary>
public sealed class AgentFoundEventArgs : EventArgs
{
    /// <summary>
    /// Initializes a new instance of AgentFoundEventArgs.
    /// </summary>
    public AgentFoundEventArgs(IPEndPoint agent, AgentVariable? agentVar)
    {
        Agent = agent ?? throw new ArgumentNullException(nameof(agent));
        AgentVar = agentVar;
    }

    /// <summary>
    /// Initializes a new instance of AgentFoundEventArgs (legacy compatibility).
    /// </summary>
    public AgentFoundEventArgs(IPEndPoint agent, Variable variable)
    {
        Agent = agent ?? throw new ArgumentNullException(nameof(agent));
        if (variable != null)
        {
            AgentVar = new AgentVariable(variable.Id, variable.Data);
        }
    }

    /// <summary>
    /// Gets agent.
    /// </summary>
    public IPEndPoint Agent { get; }

    /// <summary>
    /// Gets the agent variable (new API).
    /// </summary>
    public AgentVariable? AgentVar { get; }

    /// <summary>
    /// Gets the variable (legacy compatibility).
    /// </summary>
    public Variable? Variable => AgentVar is null ? null : new Variable(AgentVar.Id.ToString(), AgentVar.Data);
}

/// <summary>
/// Represents the AgentVariable type.
/// </summary>
public sealed class AgentVariable
{
    /// <summary>
    /// Initializes a new instance of AgentVariable.
    /// </summary>
    public AgentVariable(ObjectIdentifier id, ISnmpData data)
    {
        Id = id;
        Data = data;
    }

    /// <summary>
    /// Gets id.
    /// </summary>
    public ObjectIdentifier Id { get; }

    /// <summary>
    /// Gets data.
    /// </summary>
    public ISnmpData Data { get; }

    /// <summary>
    /// Returns a string representation of the current value.
    /// </summary>
    public override string ToString()
    {
        return $"{Id} = {Data}";
    }
}

/// <summary>
/// Discoverer class to discover SNMP agents in the same network.
/// </summary>
public sealed class Discoverer
{
    /// <summary>
    /// Occurs when an SNMP agent is found.
    /// </summary>
    public event EventHandler<AgentFoundEventArgs>? AgentFound;

    /// <summary>
    /// Occurs when an exception is raised during discovery.
    /// </summary>
    public event EventHandler<ExceptionRaisedEventArgs>? ExceptionRaised;

    /// <summary>
    /// Discovers agents of the specified version in a specific time interval.
    /// </summary>
    public void Discover(VersionCode version, IPEndPoint broadcastAddress, OctetString community, CancellationToken token)
    {
        try
        {
            DiscoverAsync(version, broadcastAddress, community, token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            // Cancellation is the normal end of a discovery.
        }
    }

    /// <summary>
    /// Discovers agents of the specified version asynchronously using a cancellation token.
    /// </summary>
    public async Task DiscoverAsync(VersionCode version, IPEndPoint broadcastAddress, OctetString community, CancellationToken token)
    {
        try
        {
            await DiscoverCoreAsync(version, broadcastAddress, community, OctetString.Empty, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ExceptionRaised?.Invoke(this, new ExceptionRaisedEventArgs(ex));
        }

        token.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// Discovers agents of the specified version in a specific time interval.
    /// </summary>
    public void Discover(VersionCode version, IPEndPoint broadcastAddress, OctetString? community, int timeout)
    {
        DiscoverAsync(version, broadcastAddress, community, timeout, OctetString.Empty).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Discovers agents of the specified version in a specific time interval.
    /// </summary>
    public void Discover(VersionCode version, IPEndPoint broadcastAddress, OctetString? community, int timeout, OctetString contextName)
    {
        DiscoverAsync(version, broadcastAddress, community, timeout, contextName).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Discovers agents of the specified version using the specified transport.
    /// </summary>
    public void Discover(VersionCode version, IPEndPoint endpoint, OctetString? community, int timeout, ISnmpTransport transport)
    {
        DiscoverAsync(version, endpoint, community, timeout, OctetString.Empty, transport).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Discovers agents of the specified version using the specified transport.
    /// </summary>
    public void Discover(VersionCode version, IPEndPoint endpoint, OctetString? community, int timeout, OctetString contextName, ISnmpTransport transport)
    {
        DiscoverAsync(version, endpoint, community, timeout, contextName, transport).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Discovers agents of the specified version in a specific time interval.
    /// </summary>
    public async Task DiscoverAsync(VersionCode version, IPEndPoint broadcastAddress, OctetString? community, int timeout)
    {
        await DiscoverAsync(version, broadcastAddress, community, timeout, OctetString.Empty).ConfigureAwait(false);
    }

    /// <summary>
    /// Discovers agents of the specified version using the specified transport.
    /// </summary>
    /// <remarks>
    /// This overload is intended for unicast probing scenarios. For UDP broadcast discovery,
    /// use the socket-based overloads.
    /// </remarks>
    public async Task DiscoverAsync(
        VersionCode version,
        IPEndPoint endpoint,
        OctetString? community,
        int timeout,
        ISnmpTransport transport)
    {
        await DiscoverAsync(version, endpoint, community, timeout, OctetString.Empty, transport).ConfigureAwait(false);
    }

    /// <summary>
    /// Discovers agents of the specified version in a specific time interval.
    /// </summary>
    public async Task DiscoverAsync(VersionCode version, IPEndPoint broadcastAddress, OctetString? community, int timeout, OctetString contextName)
    {
        if (broadcastAddress == null)
        {
            throw new ArgumentNullException(nameof(broadcastAddress));
        }

        if (timeout < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        using var source = new CancellationTokenSource(timeout);
        await DiscoverCoreAsync(version, broadcastAddress, community, contextName, source.Token).ConfigureAwait(false);
    }

    // Returns normally when the token is canceled.
    private async Task DiscoverCoreAsync(VersionCode version, IPEndPoint broadcastAddress, OctetString? community, OctetString contextName, CancellationToken token)
    {
        if (broadcastAddress == null)
        {
            throw new ArgumentNullException(nameof(broadcastAddress));
        }

        var addressFamily = broadcastAddress.AddressFamily;
        var any = addressFamily == AddressFamily.InterNetworkV6
            ? IPAddress.IPv6Any
            : IPAddress.Any;

        using var socket = new Socket(addressFamily, SocketType.Dgram, ProtocolType.Udp);
        if (addressFamily == AddressFamily.InterNetwork)
        {
            socket.EnableBroadcast = true;
        }

        socket.Bind(new IPEndPoint(any, 0));

        var (id, probe) = CreateProbe(version, community, contextName);
        await socket.SendToAsync(probe.AsMemory(), SocketFlags.None, broadcastAddress).ConfigureAwait(false);

        var senderAddress = new SocketAddress(addressFamily);
        var buffer = ArrayPool<byte>.Shared.Rent(65535);
        try
        {
            while (!token.IsCancellationRequested)
            {
                int bytesReceived;
                try
                {
                    bytesReceived = await socket.ReceiveFromAsync(
                        buffer.AsMemory(),
                        SocketFlags.None,
                        senderAddress,
                        token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
                {
                    continue;
                }

                var remoteEndPoint = (IPEndPoint)new IPEndPoint(
                    addressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any,
                    0).Create(senderAddress);

                if (TryParseResponse(buffer.AsSpan(0, bytesReceived), version, id, out var variable))
                {
                    AgentFound?.Invoke(this, new AgentFoundEventArgs(remoteEndPoint, variable));
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Discovers agents of the specified version using the specified transport.
    /// </summary>
    /// <remarks>
    /// This overload is intended for unicast probing scenarios. For UDP broadcast discovery,
    /// use the socket-based overloads.
    /// </remarks>
    public async Task DiscoverAsync(
        VersionCode version,
        IPEndPoint endpoint,
        OctetString? community,
        int timeout,
        OctetString contextName,
        ISnmpTransport transport)
    {
        if (endpoint == null)
        {
            throw new ArgumentNullException(nameof(endpoint));
        }

        if (transport == null)
        {
            throw new ArgumentNullException(nameof(transport));
        }

        if (timeout < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        var (id, probe) = CreateProbe(version, community, contextName);
        using var cts = new CancellationTokenSource(timeout);

        await transport.SendAsync(probe.AsMemory(), endpoint, cts.Token).ConfigureAwait(false);

        while (!cts.IsCancellationRequested)
        {
            try
            {
                var incoming = await transport.ReceiveAsync(endpoint, cts.Token).ConfigureAwait(false);
                if (!TryParseResponse(incoming.Span, version, id, out var variable))
                {
                    continue;
                }

                AgentFound?.Invoke(this, new AgentFoundEventArgs(endpoint, variable));

                // TCP discovery is request/response; a single parsed response is enough.
                if (transport is BasicTcpTransport)
                {
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    // The ID is the message ID for v3, and the request ID for other versions.
    private static (int Id, byte[] Bytes) CreateProbe(VersionCode version, OctetString? community, OctetString contextName)
    {
        if (version == VersionCode.V3)
        {
            var messageId = Messenger.NextMessageId;
            return (messageId, new Discovery(messageId, Messenger.NextRequestId, Messenger.MaxMessageSize, SnmpType.GetRequestPdu, contextName).ToBytes());
        }

        var pdu = new GetRequestPdu
        {
            RequestId = Messenger.NextRequestId,
            VariableBindings = new VarBindList(new Variable("1.3.6.1.2.1.1.1.0"))
        };

        ISnmpMessage message = version switch
        {
            VersionCode.V1 => new SnmpV1Message
            {
                Community = community ?? OctetString.Empty,
                Scope = pdu
            },
            VersionCode.V2 => new SnmpV2Message
            {
                Community = community ?? OctetString.Empty,
                Scope = pdu
            },
            _ => throw new NotSupportedException($"Unsupported discovery version: {version}")
        };

        return (pdu.RequestId, message.Encode());
    }

    // Anyone can send packets to the discovery port, so ignore those that do not answer the probe.
    private static bool TryParseResponse(ReadOnlySpan<byte> packet, VersionCode version, int id, out AgentVariable? variable)
    {
        variable = null;
        try
        {
            // The decoder reads from memory, so copy from the span.
            var encoded = packet.ToArray();
            Pdu? pdu;
            if (version == VersionCode.V3)
            {
                var message = SnmpDecoder.Decode(encoded, SnmpV3Message.ReadFrom);
                if (message.Header.MsgId != id || message.Scope?.Pdu is not (ReportPdu or ResponsePdu))
                {
                    return false;
                }

                pdu = message.Scope.Pdu;
            }
            else
            {
                pdu = (version == VersionCode.V1
                    ? SnmpDecoder.Decode(encoded, SnmpV1Message.ReadFrom).Scope
                    : SnmpDecoder.Decode(encoded, SnmpV2Message.ReadFrom).Scope) as Pdu;
                if (pdu is not ResponsePdu || pdu.RequestId != id)
                {
                    return false;
                }
            }

            variable = Convert(pdu.VariableBindings?.FirstOrDefault());
            return true;
        }
        catch (SnmpDecodeException)
        {
            return false;
        }
    }

    private static AgentVariable? Convert(Variable? variable)
    {
        if (variable == null)
        {
            return null;
        }

        var value = variable.Value;
        return new AgentVariable(value.Id, value.Data);
    }
}
