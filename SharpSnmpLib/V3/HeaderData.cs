using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Security;
using System.ComponentModel.DataAnnotations;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Represents the HeaderData type.
    /// </summary>
    public class HeaderData : ISnmpData
    {
        /// <summary>
        /// Gets msg Id.
        /// </summary>
        public int MsgId { get; set; }

        /// <summary>
        /// Gets msg Max Size.
        /// </summary>
        [Range(384, int.MaxValue)]
        public int MsgMaxSize { get; set; } = 65536;

        /// <summary>
        /// Gets msg Flags.
        /// </summary>
        public MsgFlag MsgFlags { get; set; }

        /// <summary>
        /// Gets msg Security Model.
        /// </summary>
        [Range(1, int.MaxValue)]
        public SecurityModel MsgSecurityModel { get; set; } = SecurityModel.Usm;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            using (_ = writer.PushSequence())
            {
                writer.WriteInteger(MsgId);

                writer.WriteInteger(MsgMaxSize);

                Span<byte> flags = stackalloc byte[1] { (byte)MsgFlags };

                writer.WriteOctetString(flags);

                writer.WriteInteger((byte)MsgSecurityModel);
            }
        }

        /// <summary>
        /// Reads a value from an ASN.1 reader.
        /// </summary>
        public static HeaderData ReadFrom(AsnReader reader)
        {
            var rootSeq = reader.ReadSequence();

            var msgId = rootSeq.ReadInt32();
            var msgMaxSize = rootSeq.ReadInt32();
            var flags = rootSeq.ReadOctetString();
            if (flags.Length == 0)
            {
                throw new AsnContentException("The message flags are missing.");
            }

            var msgSecurityModel = rootSeq.ReadInt32();
            rootSeq.ThrowIfNotEmpty();

            return new HeaderData
            {
                MsgId = msgId,
                MsgMaxSize = msgMaxSize,
                MsgFlags = (MsgFlag)flags[0],
                MsgSecurityModel = (SecurityModel)msgSecurityModel
            };
        }
    }
}
