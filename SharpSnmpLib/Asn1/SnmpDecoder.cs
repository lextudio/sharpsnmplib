using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// The entry point for decoding received bytes. The <c>ReadFrom</c> methods report malformed content with
    /// <see cref="AsnContentException"/>, as <see cref="AsnReader"/> does. It becomes an SNMP exception here.
    /// </summary>
    internal static class SnmpDecoder
    {
        /// <summary>
        /// Decodes the first value in the data. Bytes after it are ignored, because decrypted data can end with padding.
        /// </summary>
        public static T Decode<T>(ReadOnlyMemory<byte> encoded, Func<AsnReader, T> readFrom)
        {
            try
            {
                return readFrom(new AsnReader(encoded, AsnEncodingRules.BER));
            }
            catch (AsnContentException ex)
            {
                throw new SnmpDecodeException($"Error parsing SNMP data: {ex.Message}", ex);
            }
        }
    }
}
