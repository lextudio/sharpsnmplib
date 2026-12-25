using System.Buffers.Binary;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// Try to consume an OctetString, optionally asserting an expected value
    /// </summary>
    public static class AsnReaderExtensions
    {
        /// <summary>
        /// Reads an OCTET STRING and optionally validates its value.
        /// </summary>
        public static void ConsumeOctetString(
            this AsnReader reader,
            ReadOnlyMemory<byte>? expectedValue = null)
        {
            ReadOnlyMemory<byte> octetString = reader.ReadOctetString();

            if (expectedValue.HasValue)
            {
                var span = expectedValue.Value.Span;
                if (!span.SequenceEqual(octetString.Span))
                {
                    throw new InvalidOperationException();
                }
            }
        }

        /// <summary>
        /// Try to consume an Int32, optionally asserting an expected value
        /// </summary>
        public static void ConsumeInt32(
            this AsnReader reader,
            int? expectedValue = null)
        {
            if (reader.TryReadInt32(out var value)
                && (!expectedValue.HasValue
                    || expectedValue == value))
            {
                return;
            }

            throw new InvalidOperationException();
        }

        /// <summary>
        /// Reads a signed 32-bit integer.
        /// </summary>
        /// <remarks>
        /// The integer methods of <see cref="AsnReader"/> refuse values that are not in the shortest form. Many agents
        /// send such values, so the integer methods here accept them. A value out of range is still an error.
        /// </remarks>
        /// <exception cref="AsnContentException">The next value is not an integer of this type.</exception>
        internal static int ReadInt32(this AsnReader reader, Asn1Tag? expectedTag = null)
        {
            var content = reader.ReadIntegerContent(expectedTag ?? Asn1Tag.Integer);
            var isNegative = (content[0] & 0x80) != 0;
            byte padding = isNegative ? (byte)0xFF : (byte)0;
            while (content.Length > sizeof(int) && content[0] == padding && (content[1] & 0x80) != 0 == isNegative)
            {
                content = content[1..];
            }

            Span<byte> value = stackalloc byte[sizeof(int)];
            value.Fill(padding);
            CopyInteger(content, value);
            return BinaryPrimitives.ReadInt32BigEndian(value);
        }

        /// <summary>
        /// Reads an unsigned 32-bit integer. Values that lack the leading zero, which look negative, are accepted.
        /// </summary>
        /// <exception cref="AsnContentException">The next value is not an integer of this type.</exception>
        internal static uint ReadUInt32(this AsnReader reader, Asn1Tag expectedTag)
        {
            Span<byte> value = stackalloc byte[sizeof(uint)];
            CopyInteger(reader.ReadIntegerContent(expectedTag).TrimStart((byte)0), value);
            return BinaryPrimitives.ReadUInt32BigEndian(value);
        }

        /// <summary>
        /// Reads an unsigned 64-bit integer. Values that lack the leading zero, which look negative, are accepted.
        /// </summary>
        /// <exception cref="AsnContentException">The next value is not an integer of this type.</exception>
        internal static ulong ReadUInt64(this AsnReader reader, Asn1Tag expectedTag)
        {
            Span<byte> value = stackalloc byte[sizeof(ulong)];
            CopyInteger(reader.ReadIntegerContent(expectedTag).TrimStart((byte)0), value);
            return BinaryPrimitives.ReadUInt64BigEndian(value);
        }

        private static ReadOnlySpan<byte> ReadIntegerContent(this AsnReader reader, Asn1Tag expectedTag)
        {
            var tag = reader.PeekTag();
            if (tag != expectedTag)
            {
                throw new AsnContentException($"Expected {expectedTag}, found {tag}.");
            }

            var content = reader.PeekContentBytes().Span;
            if (content.IsEmpty)
            {
                throw new AsnContentException("The integer has no content.");
            }

            reader.ReadEncodedValue();
            return content;
        }

        private static void CopyInteger(ReadOnlySpan<byte> content, Span<byte> destination)
        {
            if (content.Length > destination.Length)
            {
                throw new AsnContentException($"The integer does not fit in {destination.Length} bytes.");
            }

            content.CopyTo(destination[^content.Length..]);
        }
    }
}
