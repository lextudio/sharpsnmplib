using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Represents the SnmpV2Message type.
    /// </summary>
    public class SnmpV2Message : ISnmpMessage
    {
        /// <summary>
        /// Represents v2.
        /// </summary>
        public VersionCode ProtocolVersion => VersionCode.V2;

        /// <summary>
        /// Gets community.
        /// </summary>
        public OctetString Community { get; set; }

        /// <summary>
        /// Gets the message scope.
        /// </summary>
        public IScope? Scope { get; init; }

        /// <summary>
        /// Cached wire bytes set when the message was parsed from the network; empty when built from scratch.
        /// </summary>
        public byte[]? RawBytes { get; set; }

        /// <inheritdoc/>
        byte[] ISnmpMessage.ToBytes() => RawBytes ?? AsnSerializableExtensions.Encode(this);

        /// <summary>
        /// Represents pdu.
        /// </summary>
        public Pdu Pdu => Scope!.Pdu;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            using (_ = writer.PushSequence())
            {
                // version
                writer.WriteInteger((int)VersionCode.V2);

                // community
                writer.WriteOctetString(Community.Octets);

                // pdu
                Scope?.WriteTo(writer);
            }
        }

        /// <inheritdoc/>
        public override string ToString() => SnmpMessageCompatibilityExtensions.Describe(this, Community, Scope?.Pdu);

        /// <summary>
        /// Reads a value from an ASN.1 reader.
        /// </summary>
        public static SnmpV2Message ReadFrom(AsnReader reader)
        {
            var rawBytes = reader.PeekEncodedValue().ToArray();
            var rootSeq = reader.ReadSequence();
            var version = rootSeq.ReadInt32();
            if (version != 1)
            {
                throw new SnmpDecodeException(
                    $"Expected version V2c(1) found {version}");
            }

            var community = OctetString.ReadFrom(rootSeq);
            var pdu = Pdu.ReadPdu(rootSeq);
            rootSeq.ThrowIfNotEmpty();
            if (pdu is not (ResponsePdu or GetRequestPdu or GetNextRequestPdu or GetBulkRequestPdu
                or InformRequestPdu or SetRequestPdu or TrapV2Pdu))
            {
                throw new SnmpDecodeException(
                    $"Unexpected PDU type {pdu.PduType} found in V2c message");
            }

            return new SnmpV2Message
            {
                Community = community,
                Scope = pdu,
                RawBytes = rawBytes
            };
        }
    }
}
