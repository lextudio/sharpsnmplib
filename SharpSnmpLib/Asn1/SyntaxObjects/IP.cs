using Lextm.SharpSnmpLib;
using System.Formats.Asn1;
using System.Text;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// The IpAddress type represents a 32-bit internet address.  It is
    /// represented as an OCTET STRING of length 4, in network byte-order
    /// </summary>
    public readonly record struct IP : ISnmpData
    {
        /// <summary>
        /// Gets address Bytes.
        /// </summary>
        public readonly byte[] AddressBytes { get; }

        /// <summary>
        /// Initializes a new instance of IP.
        /// </summary>
        public IP(string address)
        {
            var parsed = System.Net.IPAddress.Parse(address);
            if (parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                throw new ArgumentException("IpAddress must be an IPv4 address.", nameof(address));
            }

            AddressBytes = parsed.GetAddressBytes();
        }

        /// <summary>
        /// Initializes a new instance of IP.
        /// </summary>
        public IP(byte[] address)
        {
            if (address.Length != 4)
            {
                throw new ArgumentException("IpAddress must be a 4-Length OctetString");
            }

            AddressBytes = address;
        }

        /// <summary>
        /// Initializes a new instance of IP.
        /// </summary>
        public IP(System.Net.IPAddress address)
        {
            AddressBytes = address.GetAddressBytes();
        }

        /// <summary>Gets the SNMP type code.</summary>
        public SnmpType TypeCode => SnmpType.IPAddress;

        /// <summary>Returns the raw address bytes.</summary>
        public byte[] GetRaw() => AddressBytes;

        /// <inheritdoc/>
        ReadOnlySpan<byte> ISnmpData.GetRaw() => AddressBytes;

        /// <inheritdoc/>
        public void WriteTo(AsnWriter writer)
        {
            writer.WriteOctetString(
                AddressBytes,
                tag: AsnTypes.IpAddress);
        }

        /// <summary>
        /// Reads a value from an ASN.1 reader.
        /// </summary>
        public static IP ReadFrom(AsnReader reader)
        {
            var octets = reader.ReadOctetString(
                expectedTag: AsnTypes.IpAddress);
            if (octets.Length != 4)
            {
                throw new AsnContentException($"An IpAddress has 4 bytes, found {octets.Length}.");
            }

            return new(octets);
        }

        /// <summary>
        /// Determines whether both values have the same bytes.
        /// </summary>
        public bool Equals(IP other) => AddressBytes.AsSpan().SequenceEqual(other.AddressBytes);

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.AddBytes(AddressBytes);
            return hash.ToHashCode();
        }

        /// <summary>
        /// Deconstructs the value into its components.
        /// </summary>
        public void Deconstruct(out System.Net.IPAddress address)
        {
            address = new System.Net.IPAddress(AddressBytes);
        }

        /// <summary>
        /// Returns a <see cref="String"/> that represents this <see cref="IP"/>.
        /// </summary>
        public override string ToString()
        {
            return new System.Net.IPAddress(AddressBytes).ToString();
        }
    }
}
