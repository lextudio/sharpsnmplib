using System;
using System.Net;
using System.Net.Sockets;
using Lextm.SharpSnmpLib.Security;

namespace Lextm.SharpSnmpLib.Messaging
{
    /// <summary>
    /// Checks that a received message answers the request it was received for.
    /// </summary>
    internal static class ResponseValidator
    {
        /// <summary>
        /// Checks whether a datagram came from the endpoint the request was sent to.
        /// </summary>
        internal static bool IsExpectedSource(IPEndPoint receiver, EndPoint source)
        {
            if (Messenger.AcceptAnySource)
            {
                return true;
            }

            if (source is not IPEndPoint actual || actual.Port != receiver.Port)
            {
                return false;
            }

            var expected = Normalize(receiver.Address);

            // Such a target never appears as the source address of an answer.
            return expected.Equals(IPAddress.Any)
                || expected.Equals(IPAddress.IPv6Any)
                || expected.Equals(IPAddress.Broadcast)
                || IsMulticast(expected)
                || expected.Equals(Normalize(actual.Address));
        }

        /// <summary>
        /// Throws if the response does not match the version, community name, user or security level of the request,
        /// or if its authentication cannot be verified.
        /// </summary>
        internal static void Validate(ISnmpMessage request, ISnmpMessage response, UserRegistry registry, IPAddress agent)
        {
            if (response.Version != request.Version)
            {
                throw ErrorException.Create($"wrong response version: expected {request.Version}, received {response.Version}", agent, response);
            }

            if (request.Version != VersionCode.V3)
            {
                if (response.Community() != request.Community())
                {
                    throw ErrorException.Create("response does not match the community name of the request", agent, response);
                }

                return;
            }

            // RFC 3412 7.2.12: only a report may use another user or a lower security level than the request.
            if (response.TypeCode() == SnmpType.ReportPdu)
            {
                return;
            }

            const Levels Mask = Levels.Authentication | Levels.Privacy;
            var level = request.Header.SecurityLevel & Mask;
            if (response.Parameters.UserName != request.Parameters.UserName || (response.Header.SecurityLevel & Mask) != level)
            {
                throw ErrorException.Create("response does not match the user or security level of the request", agent, response);
            }

            // Keys are localized per engine, so the key of one engine must not be enough to answer for another.
            var engine = request.Parameters.EngineId;
            if (engine != null && engine != OctetString.Empty && response.Parameters.EngineId != engine)
            {
                throw ErrorException.Create("response does not match the engine ID of the request", agent, response);
            }

            // The default provider accepts any digest, so an authenticated exchange needs the real one to be registered.
            if (response.Parameters.IsInvalid
                || ((level & Levels.Authentication) != 0
                    && registry.Find(request.Parameters.UserName!)?.AuthenticationProvider is null or DefaultAuthenticationProvider))
            {
                throw ErrorException.Create("authentication of the response failed", agent, response);
            }
        }

        private static IPAddress Normalize(IPAddress address)
        {
            if (address.AddressFamily != AddressFamily.InterNetworkV6)
            {
                return address;
            }

            // The scope of a link-local address is often left out of the target.
            return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : new IPAddress(address.GetAddressBytes());
        }

        private static bool IsMulticast(IPAddress address)
        {
            return address.IsIPv6Multicast
                || (address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes()[0] is >= 224 and < 240);
        }
    }
}
