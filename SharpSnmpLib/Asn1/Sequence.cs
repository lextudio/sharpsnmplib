using System.Collections;
using System.Collections.Generic;
using System.Formats.Asn1;
using System.Text;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// SEQUENCE type.
    /// </summary>
    public sealed class Sequence : ISnmpData
    {
        private readonly List<ISnmpData> _list = new();
        private readonly byte[]? _length;

        /// <summary>
        /// Initializes a new instance of <see cref="Sequence"/>.
        /// </summary>
        public Sequence() { }

        /// <summary>
        /// Initializes a new instance of <see cref="Sequence"/>. Null items are skipped.
        /// </summary>
        /// <param name="length">Original length octets, if any.</param>
        /// <param name="items">The elements.</param>
        public Sequence(byte[]? length, params ISnmpData?[] items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            _list.AddRange(items.Where(item => item != null)!);
            _length = length;
        }

        /// <summary>
        /// Initializes a new instance of <see cref="Sequence"/>. Null items are skipped.
        /// </summary>
        public Sequence(IEnumerable<ISnmpData> items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            _list.AddRange(items.Where(item => item != null));
        }

        /// <inheritdoc/>
        public SnmpType TypeCode => SnmpType.Sequence;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            if (writer == null) throw new ArgumentNullException(nameof(writer));
            using (writer.PushSequence())
            {
                foreach (var item in _list)
                {
                    item.WriteTo(writer);
                }
            }
        }

        /// <summary>
        /// Gets element count.
        /// </summary>
        public int Length => _list.Count;

        /// <summary>
        /// Gets element at index.
        /// </summary>
        public ISnmpData this[int index] => _list[index];

        /// <inheritdoc/>
        public override string ToString()
        {
            var result = new StringBuilder("SNMP SEQUENCE: ");
            foreach (var item in _list)
            {
                result.Append(item).Append("; ");
            }

            return result.ToString();
        }

        /// <summary>
        /// Gets the length bytes.
        /// </summary>
        public byte[]? GetLengthBytes() => _length;

        /// <inheritdoc/>
        public IEnumerator GetEnumerator() => _list.GetEnumerator();
    }
}
