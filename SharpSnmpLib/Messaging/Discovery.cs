using System.Formats.Asn1;
using System.Globalization;
using System.Net;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Security;
using Lextm.SharpSnmpLib.Messaging;

namespace Lextm.SharpSnmpLib.Messaging;

/// <summary>
/// Discovery class that participates in SNMP v3 discovery process.
/// </summary>
public sealed class Discovery
{
    private readonly int _messageId;
    private readonly int _requestId;
    private readonly int _maxMessageSize;
    private readonly SnmpType _type;
    private readonly string _contextName;

    /// <summary>
    /// Initializes a new instance of Discovery.
    /// </summary>
    /// <param name="messageId">The message id.</param>
    /// <param name="requestId">The request id.</param>
    /// <param name="maxMessageSize">The max size of message.</param>
    public Discovery(int messageId, int requestId, int maxMessageSize)
        : this(messageId, requestId, maxMessageSize, SnmpType.GetRequestPdu, string.Empty)
    {
    }

    /// <summary>
    /// Initializes a new instance of Discovery.
    /// </summary>
    /// <param name="messageId">The message id.</param>
    /// <param name="requestId">The request id.</param>
    /// <param name="maxMessageSize">The max size of message.</param>
    /// <param name="type">Message type.</param>
    public Discovery(int messageId, int requestId, int maxMessageSize, SnmpType type)
        : this(messageId, requestId, maxMessageSize, type, string.Empty)
    {
    }

    /// <summary>
    /// Initializes a new instance of Discovery.
    /// </summary>
    /// <param name="messageId">The message id.</param>
    /// <param name="requestId">The request id.</param>
    /// <param name="maxMessageSize">The max size of message.</param>
    /// <param name="type">Message type.</param>
    /// <param name="contextName">Scoped context name for v3 discovery.</param>
    public Discovery(int messageId, int requestId, int maxMessageSize, SnmpType type, OctetString contextName)
        : this(messageId, requestId, maxMessageSize, type, contextName.ToString())
    {
    }

    /// <summary>
    /// Initializes a new instance of Discovery.
    /// </summary>
    /// <param name="messageId">The message id.</param>
    /// <param name="requestId">The request id.</param>
    /// <param name="maxMessageSize">The max size of message.</param>
    /// <param name="type">Message type.</param>
    /// <param name="contextName">Scoped context name for v3 discovery.</param>
    public Discovery(int messageId, int requestId, int maxMessageSize, SnmpType type, string contextName)
    {
        if (contextName == null)
        {
            throw new ArgumentNullException(nameof(contextName));
        }

        _messageId = messageId;
        _requestId = requestId;
        _maxMessageSize = maxMessageSize;
        _type = type;
        _contextName = contextName;

        // validate immediately so constructor behavior matches legacy expectations.
        _ = CreateDiscoveryPdu(type, requestId);
    }

    /// <summary>
    /// Gets the response message.
    /// </summary>
    /// <param name="timeout">
    /// The timeout value in milliseconds. 0 and -1 indicate infinite timeout.
    /// </param>
    /// <param name="receiver">The receiver endpoint.</param>
    /// <returns>A parsed report message.</returns>
    public ReportMessage GetResponse(int timeout, IPEndPoint receiver)
    {
        using var transport = new BasicUdpTransport(receiver);
        return GetResponse(timeout, receiver, transport);
    }

    /// <summary>
    /// Gets the response message using the specified transport.
    /// </summary>
    /// <param name="timeout">
    /// The timeout value in milliseconds. 0 and -1 indicate infinite timeout.
    /// </param>
    /// <param name="receiver">The receiver endpoint.</param>
    /// <param name="transport">The transport to use for send/receive.</param>
    /// <returns>A parsed report message.</returns>
    public ReportMessage GetResponse(int timeout, IPEndPoint receiver, ISnmpTransport transport)
    {
        if (timeout < -1)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        if (transport == null)
        {
            throw new ArgumentNullException(nameof(transport));
        }

        if (timeout == 0 || timeout == -1)
        {
            return GetResponseAsync(receiver, transport).GetAwaiter().GetResult();
        }

        try
        {
            // Cancel the receive operation, so that it does not outlive this call and take a later response.
            using var source = new CancellationTokenSource(timeout);
            return GetResponseAsync(receiver, transport, source.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException ex)
        {
            throw new TimeoutException($"Discovery timed out after {timeout} milliseconds.", ex);
        }
    }

    /// <summary>
    /// Gets response Async.
    /// </summary>
    /// <param name="receiver">The receiver endpoint.</param>
    /// <returns>A parsed report message.</returns>
    public async Task<ReportMessage> GetResponseAsync(IPEndPoint receiver)
    {
        using var transport = new BasicUdpTransport(receiver);
        return await GetResponseAsync(receiver, transport).ConfigureAwait(false);
    }

    /// <summary>Gets response asynchronously with cancellation.</summary>
    public async Task<ReportMessage> GetResponseAsync(IPEndPoint receiver, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var transport = new BasicUdpTransport(receiver);
        return await GetResponseAsync(receiver, transport, token).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets response Async using the specified transport.
    /// </summary>
    /// <param name="receiver">The receiver endpoint.</param>
    /// <param name="transport">The transport to use for send/receive.</param>
    /// <returns>A parsed report message.</returns>
    public Task<ReportMessage> GetResponseAsync(IPEndPoint receiver, ISnmpTransport transport)
    {
        return GetResponseAsync(receiver, transport, CancellationToken.None);
    }

    private async Task<ReportMessage> GetResponseAsync(IPEndPoint receiver, ISnmpTransport transport, CancellationToken token)
    {
        if (receiver == null)
        {
            throw new ArgumentNullException(nameof(receiver));
        }

        if (transport == null)
        {
            throw new ArgumentNullException(nameof(transport));
        }

        var outbound = ToBytes();
        await transport.SendAsync(outbound, receiver, token).ConfigureAwait(false);

        var incoming = await transport.ReceiveAsync(receiver, token).ConfigureAwait(false);
        var reader = new AsnReader(incoming, AsnEncodingRules.BER);
        var response = SnmpV3Message.ReadFrom(reader);
        if (response.Header.MsgId != _messageId)
        {
            throw new SnmpException($"wrong response sequence: expected {_messageId}, received {response.Header.MsgId}");
        }

        return new ReportMessage(response);
    }

    /// <summary>
    /// Serializes the message to a byte array.
    /// </summary>
    /// <returns>Encoded bytes.</returns>
    public byte[] ToBytes()
    {
        return CreateMessage().Encode();
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Format(
            CultureInfo.InvariantCulture,
            "discovery class: message id: {0}; request id: {1}",
            _messageId,
            _requestId);
    }

    private SnmpV3Message CreateMessage()
    {
        var scope = new Scope
        {
            ContextEngineId = ReadOnlyMemory<byte>.Empty,
            ContextName = _contextName,
            Pdu = CreateDiscoveryPdu(_type, _requestId)
        };

        return new SnmpV3Message
        {
            Header = new HeaderData
            {
                MsgId = _messageId,
                MsgMaxSize = _maxMessageSize,
                MsgFlags = MsgFlag.Reportable,
                MsgSecurityModel = SecurityModel.Usm
            },
            SecurityParameters = new UsmSecurityParameters
            {
                SecurityName = OctetString.Empty,
                EngineId = Memory<byte>.Empty,
                EngineBoots = 0,
                EngineTime = 0,
                AuthParams = Memory<byte>.Empty,
                PrivParams = Memory<byte>.Empty
            },
            Scope = scope
        };
    }

    private static Pdu CreateDiscoveryPdu(SnmpType type, int requestId)
    {
        return type switch
        {
            SnmpType.GetRequestPdu => new GetRequestPdu
            {
                RequestId = requestId,
                VariableBindings = new VarBindList()
            },
            SnmpType.GetNextRequestPdu => new GetNextRequestPdu
            {
                RequestId = requestId,
                VariableBindings = new VarBindList()
            },
            SnmpType.GetBulkRequestPdu => new GetBulkRequestPdu
            {
                RequestId = requestId,
                NonRepeaters = 0,
                MaxRepetitions = 0,
                VariableBindings = new VarBindList()
            },
            SnmpType.SetRequestPdu => new SetRequestPdu
            {
                RequestId = requestId,
                VariableBindings = new VarBindList()
            },
            SnmpType.InformRequestPdu => new InformRequestPdu
            {
                RequestId = requestId,
                TimeStamp = 0,
                Enterprise = new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1"),
                VariableBindings = new VarBindList(
                    new Variable("1.3.6.1.2.1.1.3.0", new TimeTicks(0)),
                    new Variable("1.3.6.1.6.3.1.1.4.1.0", new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1")))
            },
            _ => throw new ArgumentException("Discovery message must be a request.", nameof(type))
        };
    }
}
