using Lextm.SharpSnmpLib;
using System;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Represents the Opaque type.
    /// </summary>
    public readonly record struct Opaque(byte[] OctetString) : ISnmpData
    {
        /// <summary>Gets the SNMP type code.</summary>
        public SnmpType TypeCode => SnmpType.Opaque;

        /// <summary>Returns the raw octets.</summary>
        public byte[] GetRaw() => OctetString ?? Array.Empty<byte>();

        /// <inheritdoc/>
        ReadOnlySpan<byte> ISnmpData.GetRaw() => OctetString;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            writer.WriteOctetString(OctetString, AsnTypes.Opaque);
        }

        /// <summary>
        /// Reads a value from an ASN.1 reader.
        /// </summary>
        public static Opaque ReadFrom(AsnReader reader)
        {
            return new(reader.ReadOctetString(AsnTypes.Opaque));
        }

        /// <summary>
        /// Determines whether both values have the same bytes.
        /// </summary>
        public bool Equals(Opaque other) => OctetString.AsSpan().SequenceEqual(other.OctetString);

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.AddBytes(OctetString);
            return hash.ToHashCode();
        }

        /// <summary>
        /// Returns the bytes as hexadecimal text.
        /// </summary>
        public override string ToString() => ByteTool.Convert(GetRaw());

        /// <summary>
        /// Performs a conversion to byte[].
        /// </summary>
        public static implicit operator byte[](Opaque o) => o.OctetString;
    }
}
