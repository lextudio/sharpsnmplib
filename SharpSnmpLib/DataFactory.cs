using Lextm.SharpSnmpLib;
using System.Formats.Asn1;
using System.IO;

namespace Lextm.SharpSnmpLib;

/// <summary>
/// Factory that creates ASN.1 data instances from encoded bytes.
/// </summary>
public static class DataFactory
{
    private const int MaxSequenceDepth = 32;

    /// <summary>
    /// Creates ASN.1 data from a full BER-encoded buffer.
    /// </summary>
    public static ISnmpData CreateSnmpData(byte[] buffer)
    {
        if (buffer == null)
        {
            throw new ArgumentNullException(nameof(buffer));
        }

        return CreateSnmpData(buffer, 0, buffer.Length);
    }

    /// <summary>
    /// Creates ASN.1 data from a BER-encoded buffer slice.
    /// </summary>
    public static ISnmpData CreateSnmpData(byte[] buffer, int index, int count)
    {
        if (buffer == null)
        {
            throw new ArgumentNullException(nameof(buffer));
        }

        if (index < 0 || count < 0 || index + count > buffer.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        if (count == 0)
        {
            throw new SnmpException("empty data buffer");
        }

        if (index == 0 && count == buffer.Length)
        {
            return Parse(buffer);
        }

        return Parse(new ReadOnlyMemory<byte>(buffer, index, count));
    }

    /// <summary>
    /// Creates ASN.1 data from a stream containing one BER value.
    /// </summary>
    public static ISnmpData CreateSnmpData(Stream stream)
    {
        if (stream == null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var payload = memory.ToArray();
        if (payload.Length == 0)
        {
            throw new SnmpException("empty data stream");
        }

        return Parse(payload);
    }

    /// <summary>
    /// Creates ASN.1 data from type + payload stream (legacy overload).
    /// </summary>
    public static ISnmpData CreateSnmpData(int type, Stream stream)
    {
        if (stream == null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        using var memory = new MemoryStream();
        memory.WriteByte((byte)type);
        stream.CopyTo(memory);
        var payload = memory.ToArray();
        return Parse(payload);
    }

    private static ISnmpData Parse(ReadOnlyMemory<byte> payload)
        => SnmpDecoder.Decode(payload, reader => Read(reader, allowPdu: true, depth: 0));

    /// <summary>
    /// Reads the value of a variable.
    /// </summary>
    /// <exception cref="AsnContentException">The value is malformed or its type is not supported.</exception>
    internal static ISnmpData ReadValue(AsnReader reader) => Read(reader, allowPdu: false, depth: 0);

    private static ISnmpData Read(AsnReader reader, bool allowPdu, int depth)
    {
        var tag = reader.PeekTag();
        if (tag == Asn1Tag.Integer)
        {
            return Integer32.ReadFrom(reader);
        }

        if (tag.HasSameClassAndValue(Asn1Tag.PrimitiveOctetString))
        {
            return OctetString.ReadFrom(reader);
        }

        if (tag == Asn1Tag.Null)
        {
            return Null.ReadFrom(reader);
        }

        if (tag == Asn1Tag.ObjectIdentifier)
        {
            return ObjectIdentifier.ReadFrom(reader);
        }

        if (tag.HasSameClassAndValue(AsnTypes.IpAddress))
        {
            return IP.ReadFrom(reader);
        }

        if (tag == AsnTypes.Counter32)
        {
            return Counter32.ReadFrom(reader);
        }

        if (tag == AsnTypes.Gauge32 || tag == AsnTypes.UInteger32)
        {
            return Gauge32.ReadFrom(reader);
        }

        if (tag == AsnTypes.TimeTicks)
        {
            return TimeTicks.ReadFrom(reader);
        }

        if (tag.HasSameClassAndValue(AsnTypes.Opaque))
        {
            return Opaque.ReadFrom(reader);
        }

        if (tag == AsnTypes.Counter64)
        {
            return Counter64.ReadFrom(reader);
        }

        // The exception values share their numbers with PDUs, and differ from them in being primitive.
        if (tag == SnmpAsnTags.NoSuchObject)
        {
            return NoSuchObject.ReadFrom(reader);
        }

        if (tag == SnmpAsnTags.NoSuchInstance)
        {
            return NoSuchInstance.ReadFrom(reader);
        }

        if (tag == SnmpAsnTags.EndOfMibView)
        {
            return EndOfMibView.ReadFrom(reader);
        }

        if (tag == Asn1Tag.Sequence)
        {
            return ReadSequence(reader, allowPdu, depth);
        }

        if (allowPdu && tag.TagClass == TagClass.ContextSpecific)
        {
            return Pdu.ReadPdu(reader);
        }

        throw new AsnContentException($"Unsupported data type: {tag}.");
    }

    private static Sequence ReadSequence(AsnReader reader, bool allowPdu, int depth)
    {
        // Every level is a recursive call, so the sender must not be able to choose the depth.
        if (depth >= MaxSequenceDepth)
        {
            throw new AsnContentException($"Sequences are nested more than {MaxSequenceDepth} levels deep.");
        }

        var sequence = reader.ReadSequence();
        var items = new List<ISnmpData>();
        while (sequence.HasData)
        {
            items.Add(Read(sequence, allowPdu, depth + 1));
        }

        return new Sequence(items);
    }
}
