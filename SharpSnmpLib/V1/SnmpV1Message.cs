using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Represents the SnmpV1Message type.
    /// </summary>
    public class SnmpV1Message : ISnmpMessage
    {
        /// <summary>
        /// Represents v1.
        /// </summary>
        public VersionCode ProtocolVersion => VersionCode.V1;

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
                // versiom
                writer.WriteInteger((int)VersionCode.V1);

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
        public static SnmpV1Message ReadFrom(AsnReader reader)
        {
            var rawBytes = reader.PeekEncodedValue().ToArray();
            var rootSeq = reader.ReadSequence();
            var version = rootSeq.ReadInt32();
            if (version != 0)
            {
                throw new SnmpDecodeException(
                    $"Expected version V1(0) found {version}");
            }

            var community = OctetString.ReadFrom(rootSeq);
            var pdu = Pdu.ReadPdu(rootSeq);
            rootSeq.ThrowIfNotEmpty();
            if (pdu is not (ResponsePdu or GetRequestPdu or GetNextRequestPdu or SetRequestPdu or TrapPdu))
            {
                throw new SnmpDecodeException(
                    $"Unexpected PDU type {pdu.PduType} found in V1 message");
            }

            return new SnmpV1Message
            {
                Community = community,
                Scope = pdu,
                RawBytes = rawBytes
            };
        }
    }
}
