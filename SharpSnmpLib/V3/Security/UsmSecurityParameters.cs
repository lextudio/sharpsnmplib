using Lextm.SharpSnmpLib;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib.Security
{
    /// <summary>
    /// Represents the UsmSecurityParameters type.
    /// </summary>
    public class UsmSecurityParameters : ISnmpData
    {
        /// <summary>
        /// Gets engine Id.
        /// </summary>
        public Memory<byte> EngineId { get; set; }

        /// <summary>
        /// count of the number of times the
        /// SNMP engine has re-booted/re-initialized since snmpEngineID
        /// was last configured
        /// </summary>
        public int EngineBoots { get; set; }

        /// <summary>
        /// the number of seconds since the
        /// snmpEngineBoots counter was last incremented
        /// </summary>
        public int EngineTime { get; set; }

        /// <summary>
        /// Gets security Name.
        /// </summary>
        public OctetString SecurityName { get; set; }

        /// <summary>
        /// Gets auth Params.
        /// </summary>
        public Memory<byte> AuthParams { get; set; } = Memory<byte>.Empty;

        /// <summary>
        /// Gets priv Params.
        /// </summary>
        public Memory<byte> PrivParams { get; set; } = Memory<byte>.Empty;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            var innerSeq = new AsnWriter(AsnEncodingRules.BER);

            using (_ = innerSeq.PushSequence())
            {
                innerSeq.WriteOctetString(EngineId.Span);

                innerSeq.WriteInteger(EngineBoots);

                innerSeq.WriteInteger(EngineTime);

                innerSeq.WriteOctetString(SecurityName.Octets);

                // Don't initialize AuthParams here - this should be handled by the authentication service
                // before message encoding to ensure consistent digest calculation
                innerSeq.WriteOctetString(AuthParams.Span);

                innerSeq.WriteOctetString(PrivParams.Span);
            }

            var innerSequence = innerSeq.Encode();

            writer.WriteOctetString(innerSequence);
        }

        /// <summary>
        /// Reads a value from an ASN.1 reader.
        /// </summary>
        public static UsmSecurityParameters ReadFrom(AsnReader reader)
        {
            var innerSeqBytes = reader.ReadOctetString();

            var innerSeqReader = new AsnReader(innerSeqBytes, AsnEncodingRules.BER);

            var innerSeq = innerSeqReader.ReadSequence();

            var engineId = innerSeq.ReadOctetString();

            var engineBoots = innerSeq.ReadInt32();

            var engineTime = innerSeq.ReadInt32();

            var userName = innerSeq.ReadOctetString();

            var authParams = innerSeq.ReadOctetString();

            var privParams = innerSeq.ReadOctetString();
            innerSeq.ThrowIfNotEmpty();

            return new()
            {
                EngineId = engineId,
                EngineBoots = engineBoots,
                EngineTime = engineTime,
                SecurityName = new OctetString(userName),
                AuthParams = authParams,
                PrivParams = privParams
            };
        }

        /// <summary>
        /// Finds the authentication parameters of an encoded message. The digest covers the message as it was sent,
        /// with these bytes set to zero.
        /// </summary>
        internal static bool TryFindAuthParams(ReadOnlyMemory<byte> encodedMessage, out int offset, out int length)
        {
            offset = 0;
            length = 0;
            var message = new AsnReader(encodedMessage, AsnEncodingRules.BER).ReadSequence();
            message.ReadEncodedValue(); // version
            message.ReadEncodedValue(); // header
            if (!message.TryReadPrimitiveOctetString(out var securityParameters))
            {
                return false;
            }

            var fields = new AsnReader(securityParameters, AsnEncodingRules.BER).ReadSequence();
            fields.ReadEncodedValue(); // engine ID
            fields.ReadEncodedValue(); // engine boots
            fields.ReadEncodedValue(); // engine time
            fields.ReadEncodedValue(); // user name
            if (!fields.TryReadPrimitiveOctetString(out var authParams))
            {
                return false;
            }

            length = authParams.Length;
            return encodedMessage.Span.Overlaps(authParams.Span, out offset);
        }
    }
}
