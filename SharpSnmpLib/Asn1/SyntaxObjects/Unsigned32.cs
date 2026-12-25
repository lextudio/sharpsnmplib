using Lextm.SharpSnmpLib;
using System.Formats.Asn1;
using System.Globalization;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Represents the Unsigned32 type.
    /// </summary>
    [System.CLSCompliant(false)]
    public readonly record struct Unsigned32(uint Value) : ISnmpData
    {
        /// <summary>
        /// Gets the SNMP type code.
        /// </summary>
        public SnmpType TypeCode => SnmpType.Unsigned32;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            writer.WriteInteger(
                Value,
                tag: AsnTypes.Unsigned32);
        }

        /// <summary>
        /// Returns a string representation of this value.
        /// </summary>
        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Deconstructs the value into its components.
        /// </summary>
        public void Deconstruct(out uint value)
        {
            value = Value;
        }

        /// <summary>
        /// Performs a conversion to uint.
        /// </summary>
        [System.CLSCompliant(false)]
        public static implicit operator uint(Unsigned32 x) => x.Value;
    }
}
