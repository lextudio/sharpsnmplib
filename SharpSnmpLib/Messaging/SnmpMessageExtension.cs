using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Security;

namespace Lextm.SharpSnmpLib.Messaging;

/// <summary>
/// Backward-compatible entry point for legacy extension APIs.
/// </summary>
public static class SnmpMessageExtension
{
    /// <summary>
    /// Gets a value indicating whether current runtime is Windows.
    /// </summary>
    public static bool IsRunningOnWindows => OperatingSystem.IsWindows();

    /// <summary>
    /// Gets a value indicating whether current runtime is macOS.
    /// </summary>
    public static bool IsRunningOnMac => OperatingSystem.IsMacOS();

    /// <summary>
    /// Gets a value indicating whether current runtime is iOS.
    /// </summary>
    public static bool IsRunningOnIOS => OperatingSystem.IsIOS();

    /// <summary>Gets message PDU type.</summary>
    public static SnmpType TypeCode(this ISnmpMessage message)
    {
        if (message == null) throw new ArgumentNullException(nameof(message));
        return message.Scope?.Pdu?.TypeCode ?? SnmpType.Unknown;
    }

    /// <summary>Gets message variable bindings.</summary>
    public static IList<Variable> Variables(this ISnmpMessage message)
    {
        if (message == null) throw new ArgumentNullException(nameof(message));
        return message.Scope?.Pdu?.VariableBindings?.ToList() ?? new List<Variable>();
    }

    /// <summary>Gets request id.</summary>
    public static int RequestId(this ISnmpMessage message)
    {
        if (message == null) throw new ArgumentNullException(nameof(message));
        return message.Scope?.RequestId ?? 0;
    }

    /// <summary>Gets message id.</summary>
    public static int MessageId(this ISnmpMessage message)
    {
        if (message == null) throw new ArgumentNullException(nameof(message));
        return message.ProtocolVersion == VersionCode.V3
            ? message.Header.MessageId
            : message.RequestId();
    }

    /// <summary>Gets the community string from the message.</summary>
    public static OctetString Community(this ISnmpMessage message)
    {
        if (message is GetRequestMessage grm)
        {
            return grm.Parameters.UserName;
        }

        return SecurityParameters.FromMessage(message).UserName;
    }

    /// <summary>Gets the PDU from the message wrapped in legacy facade.</summary>
    public static ISnmpPdu Pdu(this ISnmpMessage message)
    {
        if (message == null) throw new ArgumentNullException(nameof(message));
        var pdu = message.Scope?.Pdu;
        if (pdu == null) throw new SnmpException("The SNMP message does not contain a scoped PDU.");
        return new LegacyPdu(pdu);
    }

    /// <summary>Synchronously sends the message to the manager.</summary>
    public static void Send(this ISnmpMessage message, EndPoint manager)
    {
        SendAsync(message, manager).GetAwaiter().GetResult();
    }

    /// <summary>Synchronously sends the message to the manager using a socket.</summary>
    public static void Send(this ISnmpMessage message, EndPoint manager, Socket socket)
    {
        SendAsync(message, manager, socket).GetAwaiter().GetResult();
    }

    /// <summary>Asynchronously sends the message to the manager.</summary>
    public static async Task SendAsync(this ISnmpMessage message, EndPoint manager)
    {
        using var socket = new Socket(manager.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        await SendAsync(message, manager, socket, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Asynchronously sends the message to the manager using a socket.</summary>
    public static async Task SendAsync(this ISnmpMessage message, EndPoint manager, Socket socket)
    {
        await SendAsync(message, manager, socket, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Asynchronously sends the message to the manager with cancellation.</summary>
    public static async Task SendAsync(this ISnmpMessage message, EndPoint manager, CancellationToken token)
    {
        using var socket = new Socket(manager.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        await SendAsync(message, manager, socket, token).ConfigureAwait(false);
    }

    /// <summary>Asynchronously sends the message to the manager using a socket with cancellation.</summary>
    public static async Task SendAsync(this ISnmpMessage message, EndPoint manager, Socket socket, CancellationToken token)
    {
        var bytes = message.Encode();
        await socket.SendToAsync(bytes, SocketFlags.None, manager, token).ConfigureAwait(false);
    }

    /// <summary>Synchronously sends and receives a response.</summary>
    public static ISnmpMessage GetResponse(this ISnmpMessage request, int timeout, IPEndPoint receiver)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        return GetResponse(request, timeout, receiver, RegistryFor(request));
    }

    /// <summary>Synchronously sends and receives a response using a registry.</summary>
    public static ISnmpMessage GetResponse(this ISnmpMessage request, int timeout, IPEndPoint receiver, UserRegistry registry)
    {
        if (receiver == null) throw new ArgumentNullException(nameof(receiver));
        using var socket = new Socket(receiver.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        return GetResponse(request, timeout, receiver, registry, socket);
    }

    /// <summary>Synchronously sends and receives a response using a socket.</summary>
    public static ISnmpMessage GetResponse(this ISnmpMessage request, int timeout, IPEndPoint receiver, Socket udpSocket)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        return GetResponse(request, timeout, receiver, RegistryFor(request), udpSocket);
    }

    /// <summary>Synchronously sends and receives a response using a registry and a socket.</summary>
    public static ISnmpMessage GetResponse(this ISnmpMessage request, int timeout, IPEndPoint receiver, UserRegistry registry, Socket udpSocket)
    {
        if (timeout < -1) throw new ArgumentOutOfRangeException(nameof(timeout));

        // 0 and -1 both mean "wait forever", as in v12.
        using var source = timeout > 0 ? new CancellationTokenSource(timeout) : new CancellationTokenSource();
        try
        {
            return ExchangeAsync(request, receiver, registry, udpSocket, source.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            throw TimeoutException.Create(receiver.Address, timeout);
        }
    }

    /// <summary>Asynchronously sends and receives a response.</summary>
    public static Task<ISnmpMessage> GetResponseAsync(this ISnmpMessage request, IPEndPoint receiver)
        => GetResponseAsync(request, receiver, CancellationToken.None);

    /// <summary>Asynchronously sends and receives a response with cancellation.</summary>
    public static Task<ISnmpMessage> GetResponseAsync(this ISnmpMessage request, IPEndPoint receiver, CancellationToken token)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        return GetResponseAsync(request, receiver, RegistryFor(request), token);
    }

    /// <summary>Asynchronously sends and receives a response using a registry.</summary>
    public static Task<ISnmpMessage> GetResponseAsync(this ISnmpMessage request, IPEndPoint receiver, UserRegistry registry)
        => GetResponseAsync(request, receiver, registry, CancellationToken.None);

    /// <summary>Asynchronously sends and receives a response using a registry with cancellation.</summary>
    public static async Task<ISnmpMessage> GetResponseAsync(this ISnmpMessage request, IPEndPoint receiver, UserRegistry registry, CancellationToken token)
    {
        if (receiver == null) throw new ArgumentNullException(nameof(receiver));
        using var socket = new Socket(receiver.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        return await ExchangeAsync(request, receiver, registry, socket, token).ConfigureAwait(false);
    }

    /// <summary>Asynchronously sends and receives a response using a socket.</summary>
    public static Task<ISnmpMessage> GetResponseAsync(this ISnmpMessage request, IPEndPoint receiver, Socket udpSocket)
        => GetResponseAsync(request, receiver, udpSocket, CancellationToken.None);

    /// <summary>Asynchronously sends and receives a response using a socket with cancellation.</summary>
    public static Task<ISnmpMessage> GetResponseAsync(this ISnmpMessage request, IPEndPoint receiver, Socket udpSocket, CancellationToken cancellationToken)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        return ExchangeAsync(request, receiver, RegistryFor(request), udpSocket, cancellationToken);
    }

    /// <summary>Asynchronously sends and receives a response using a registry and a socket.</summary>
    public static Task<ISnmpMessage> GetResponseAsync(this ISnmpMessage request, IPEndPoint receiver, UserRegistry registry, Socket udpSocket)
        => ExchangeAsync(request, receiver, registry, udpSocket, CancellationToken.None);

    /// <summary>Asynchronously sends and receives a response using a registry, socket, and cancellation.</summary>
    public static Task<ISnmpMessage> GetResponseAsync(this ISnmpMessage request, IPEndPoint receiver, UserRegistry registry, Socket udpSocket, CancellationToken cancellationToken)
        => ExchangeAsync(request, receiver, registry, udpSocket, cancellationToken);

    private static UserRegistry RegistryFor(ISnmpMessage request)
    {
        var registry = new UserRegistry();
        if (request.ProtocolVersion == VersionCode.V3)
        {
            var privacy = request switch
            {
                ILegacyV3Request v3Req => v3Req.Privacy,
                InformRequestMessage { Privacy: { } informPrivacy } => informPrivacy,
                _ => new DefaultPrivacyProvider()
            };
            registry.Add(request.Parameters.UserName, privacy);
        }

        return registry;
    }

    private static async Task<ISnmpMessage> ExchangeAsync(ISnmpMessage request, IPEndPoint receiver, UserRegistry registry, Socket udpSocket, CancellationToken token)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (receiver == null) throw new ArgumentNullException(nameof(receiver));
        if (registry == null) throw new ArgumentNullException(nameof(registry));
        if (udpSocket == null) throw new ArgumentNullException(nameof(udpSocket));

        var requestCode = request.TypeCode();
        if (requestCode == SnmpType.TrapV1Pdu || requestCode == SnmpType.TrapV2Pdu || requestCode == SnmpType.ReportPdu)
            throw new InvalidOperationException($"not a request message: {requestCode}");

        var payload = request.Encode();
        udpSocket.ReceiveBufferSize = Messenger.MaxMessageSize;

        try
        {
            await udpSocket.SendToAsync(payload, SocketFlags.None, receiver, token).ConfigureAwait(false);
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut || ex.SocketErrorCode == SocketError.WouldBlock)
        {
            throw TimeoutException.Create(receiver.Address, 0);
        }

        var reply = new byte[udpSocket.ReceiveBufferSize];
        EndPoint remote = udpSocket.AddressFamily == AddressFamily.InterNetworkV6
            ? new IPEndPoint(IPAddress.IPv6Any, 0)
            : new IPEndPoint(IPAddress.Any, 0);

        SocketReceiveFromResult result;
        try
        {
            // Datagrams from other endpoints do not answer this request.
            do
            {
                result = await udpSocket.ReceiveFromAsync(reply.AsMemory(), SocketFlags.None, remote, token).ConfigureAwait(false);
            }
            while (!UdpSource.Matches(receiver, result.RemoteEndPoint));
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut || ex.SocketErrorCode == SocketError.WouldBlock)
        {
            throw TimeoutException.Create(receiver.Address, 0);
        }

        var response = MessageFactory.ParseMessages(reply, 0, result.ReceivedBytes, registry, throwOnV3SecurityError: true)[0];
        var responseCode = response.TypeCode();
        if (responseCode != SnmpType.ResponsePdu && responseCode != SnmpType.ReportPdu)
            throw new SnmpException($"wrong response type: {responseCode}");

        var requestId = request.MessageId();
        var responseId = response.MessageId();
        if (responseId != requestId)
            throw new SnmpException($"wrong response sequence: expected {requestId}, received {responseId}");

        if (response.ProtocolVersion != request.ProtocolVersion)
            throw new SnmpException($"wrong response version: expected {request.ProtocolVersion}, received {response.ProtocolVersion}");

        if (request.ProtocolVersion != VersionCode.V3)
        {
            if (response.Parameters.UserName != request.Parameters.UserName)
                throw new SnmpException("response does not match the community name of the request");
        }
        else
        {
            // The default provider accepts any digest, so an authenticated exchange needs the real one to be registered.
            if (responseCode != SnmpType.ReportPdu
                && (request.Header.SecurityLevel & Levels.Authentication) != 0
                && registry.Find(request.Parameters.UserName)?.AuthenticationProvider is null or DefaultAuthenticationProvider)
            {
                throw new SnmpException("the response cannot be authenticated because the registry has no authentication provider for the user");
            }

            // RFC 3412 section 7.2.12: a response must use the user and security level of its request.
            // Only reports may arrive with a lower level.
            if (responseCode != SnmpType.ReportPdu
                && !V3ResponseSecurity.Matches(
                    request.Parameters.UserName,
                    request.Header.SecurityLevel,
                    response.Parameters.UserName,
                    response.Header.SecurityLevel))
            {
                throw new SnmpException("response does not match the user or security level of the request");
            }

            if (responseCode != SnmpType.ReportPdu
                && !V3ResponseSecurity.MatchesEngine(request.Parameters.EngineId.GetRaw(), response.Parameters.EngineId.GetRaw()))
            {
                throw new SnmpException("response does not match the engine ID of the request");
            }
        }

        return response;
    }
}
