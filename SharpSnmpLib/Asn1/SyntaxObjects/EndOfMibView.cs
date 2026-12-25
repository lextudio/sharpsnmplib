using Lextm.SharpSnmpLib;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Represents the EndOfMibView type.
    /// </summary>
    public readonly record struct EndOfMibView : ISnmpData
    {
        /// <summary>
        /// Initializes a new instance of EndOfMibView.
        /// </summary>
        public EndOfMibView() { }

        /// <summary>
        /// Gets the SNMP type code.
        /// </summary>
        public new SnmpType TypeCode => SnmpType.EndOfMibView;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            writer.WriteNull(tag: SnmpAsnTags.EndOfMibView);
        }

        /// <summary>
        /// Reads a value from an ASN.1 reader.
        /// </summary>
        public static EndOfMibView ReadFrom(AsnReader reader)
        {
            reader.ReadNull(SnmpAsnTags.EndOfMibView);
            return new();
        }

        /// <summary>
        /// Returns a string representation of this value.
        /// </summary>
        public override string ToString() => nameof(EndOfMibView);
    }
}
