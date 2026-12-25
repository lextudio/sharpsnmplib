using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Represents the SnmpV3Message type.
    /// </summary>
    public class SnmpV3Message : ISnmpMessage
    {
        /// <summary>
        /// Represents v3.
        /// </summary>
        public VersionCode ProtocolVersion => VersionCode.V3;

        /// <summary>
        /// Gets header.
        /// </summary>
        public required HeaderData Header { get; set; }

        /// <summary>
        /// Gets security Parameters.
        /// </summary>
        public required UsmSecurityParameters SecurityParameters { get; set; }

        /// <summary>
        /// Gets encrypted Scoped Pdu.
        /// </summary>
        public ReadOnlyMemory<byte> EncryptedScopedPdu { get; set; }

        /// <summary>
        /// Gets the message scope.
        /// </summary>
        public IScope? Scope { get; set; }

        /// <summary>
        /// Cached wire bytes set when the message was parsed from the network; empty when built from scratch.
        /// </summary>
        public byte[]? RawBytes { get; set; }

        /// <inheritdoc/>
        byte[] ISnmpMessage.ToBytes() => RawBytes ?? AsnSerializableExtensions.Encode(this);

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            using (_ = writer.PushSequence())
            {
                // version
                writer.WriteInteger((int)VersionCode.V3);

                Header.WriteTo(writer);

                SecurityParameters.WriteTo(writer);

                // Write either the encrypted data or the ScopedPdu based on privacy flag
                if (Header.MsgFlags.HasFlag(MsgFlag.Priv))
                {
                    if (EncryptedScopedPdu.IsEmpty)
                    {
                        throw new InvalidOperationException("Encrypted scoped PDU is required when privacy flag is set");
                    }

                    writer.WriteOctetString(EncryptedScopedPdu.Span);
                }
                else
                {
                    if (Scope == null)
                    {
                        throw new InvalidOperationException("Scoped PDU is required when privacy flag is not set");
                    }

                    Scope.WriteTo(writer);
                }
            }
        }

        /// <inheritdoc/>
        public override string ToString() => SnmpMessageCompatibilityExtensions.Describe(this, SecurityParameters.SecurityName, Scope?.Pdu);

        /// <summary>
        /// Reads a value from an ASN.1 reader.
        /// </summary>
        public static SnmpV3Message ReadFrom(AsnReader reader)
        {
            var rawBytes = reader.PeekEncodedValue().ToArray();

            // Message ::= SEQUENCE
            var rootSeq = reader.ReadSequence(expectedTag: Asn1Tag.Sequence);

            // version INTEGER
            var version = rootSeq.ReadInt32();
            if (version != (int)VersionCode.V3)
            {
                throw new SnmpDecodeException(
                    $"Expected version V3(3) found {version}");
            }

            var globalData = HeaderData.ReadFrom(rootSeq);

            var usmSecurityParams = UsmSecurityParameters.ReadFrom(rootSeq);

            var msg = new SnmpV3Message
            {
                Header = globalData,
                SecurityParameters = usmSecurityParams,
                RawBytes = rawBytes
            };

            if (globalData.MsgFlags.HasFlag(MsgFlag.Priv))
            {
                msg.EncryptedScopedPdu = rootSeq.ReadOctetString();
            }
            else
            {
                msg.Scope = Lextm.SharpSnmpLib.Scope.ReadFrom(rootSeq);
            }

            rootSeq.ThrowIfNotEmpty();
            return msg;
        }
    }
}
