using Lextm.SharpSnmpLib;
using System.Formats.Asn1;
using System.Globalization;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Represents the Integer32 type.
    /// </summary>
    public readonly record struct Integer32(int Value) : ISnmpData
    {
        /// <summary>
        /// Zero value.
        /// </summary>
        public static readonly Integer32 Zero = new(0);

        /// <summary>Gets the SNMP type code.</summary>
        public SnmpType TypeCode => SnmpType.Integer32;

        /// <summary>Returns the value as Int32.</summary>
        public int ToInt32() => Value;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            writer.WriteInteger(
                Value,
                tag: AsnTypes.Integer32);
        }

        /// <summary>
        /// Deconstructs the value into its components.
        /// </summary>
        public void Deconstruct(out int value)
        {
            value = Value;
        }

        /// <summary>
        /// Returns a string representation of this value.
        /// </summary>
        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Reads a value from an ASN.1 reader.
        /// </summary>
        public static Integer32 ReadFrom(AsnReader reader)
        {
            return new(reader.ReadInt32());
        }

        /// <summary>
        /// Performs a conversion to int.
        /// </summary>
        public static implicit operator int(Integer32 x) => x.Value;

        /// <summary>
        /// Performs an implicit conversion from int.
        /// </summary>
        public static implicit operator Integer32(int value) => new(value);
    }
}
