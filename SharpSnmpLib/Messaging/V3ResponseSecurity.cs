using Lextm.SharpSnmpLib.Security;

namespace Lextm.SharpSnmpLib.Messaging;

/// <summary>
/// Checks that an SNMPv3 response has the security properties of the request it answers.
/// </summary>
internal static class V3ResponseSecurity
{
    private const Levels Mask = Levels.Authentication | Levels.Privacy;

    internal static bool Matches(OctetString requestUser, Levels requestLevel, OctetString responseUser, Levels responseLevel)
    {
        return requestUser == responseUser && (requestLevel & Mask) == (responseLevel & Mask);
    }
}
