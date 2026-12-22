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

    /// <summary>
    /// Checks that a response comes from the engine its request was sent to. Keys are localized per engine, so without
    /// this check the key of one engine is enough to answer for all others with the same passphrase.
    /// </summary>
    internal static bool MatchesEngine(ReadOnlySpan<byte> requestEngine, ReadOnlySpan<byte> responseEngine)
    {
        return requestEngine.IsEmpty || requestEngine.SequenceEqual(responseEngine);
    }
}
