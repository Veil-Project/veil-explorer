using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class VeilSerializationTests
{
    [Fact]
    public void ReadsPrimitiveValuesAndByteArraysInSequence()
    {
        var data = new byte[1 + 1 + 2 + 4 + 8 + 32 + 3];
        var offset = 0;
        data[offset++] = 1;
        data[offset++] = 0xFF;
        BitConverter.GetBytes((short)1234).CopyTo(data, offset);
        offset += 2;
        BitConverter.GetBytes(0x12345678u).CopyTo(data, offset);
        offset += 4;
        BitConverter.GetBytes(0x1234567890L).CopyTo(data, offset);
        offset += 8;
        Enumerable.Range(0, 32).Select(value => (byte)value).ToArray().CopyTo(data, offset);
        offset += 32;
        new byte[] { 9, 8, 7 }.CopyTo(data, offset);

        var serializer = new VeilSerialization(data);
        serializer.ReadBool(out var boolean);
        serializer.ReadByte(out var byteValue);
        serializer.ReadShort(out var shortValue);
        serializer.ReadUint(out var uintValue);
        serializer.ReadLong(out var longValue);

        Assert.True(boolean);
        Assert.Equal(0xFF, byteValue);
        Assert.Equal(1234, shortValue);
        Assert.Equal(0x12345678u, uintValue);
        Assert.Equal(0x1234567890L, longValue);
        Assert.Equal(Enumerable.Range(0, 32).Select(value => (byte)value), serializer.ReadHash256());
        Assert.Equal(new byte[] { 9, 8, 7 }, serializer.ReadByteArray(3));
    }

    [Theory]
    [InlineData(new byte[] { 42 }, 42UL)]
    [InlineData(new byte[] { 253, 253, 0 }, 253UL)]
    [InlineData(new byte[] { 254, 0, 0, 1, 0 }, 65536UL)]
    [InlineData(new byte[] { 255, 0, 0, 0, 0, 1, 0, 0, 0 }, 4294967296UL)]
    public void ReadCompactSize_ReadsCanonicalEncodings(byte[] encoded, ulong expected)
    {
        var serializer = new VeilSerialization(encoded);

        serializer.ReadCompactSize(out var actual);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(new byte[] { 253, 252, 0 })]
    [InlineData(new byte[] { 254, 255, 255, 0, 0 })]
    [InlineData(new byte[] { 255, 255, 255, 255, 255, 0, 0, 0, 0 })]
    public void ReadCompactSize_RejectsNonCanonicalEncodings(byte[] encoded)
    {
        var serializer = new VeilSerialization(encoded);

        Assert.Throws<Exception>(() => serializer.ReadCompactSize(out _));
    }

    [Fact]
    public void ReadVarInt_UsesContinuationBits()
    {
        var serializer = new VeilSerialization([0x80, 0x00]);

        serializer.ReadVarInt(out var value);

        Assert.Equal(128UL, value);
    }

    [Fact]
    public void ReadByte_ThrowsWhenSourceDataIsMissing()
    {
        var serializer = new VeilSerialization();

        Assert.Throws<ArgumentNullException>(() => serializer.ReadByte(out _));
    }

    [Fact]
    public void Deserialize_CallsSerializableImplementation()
    {
        var value = VeilSerialization.Deserialize<SerializableValue>([42], mode: 1);

        Assert.Equal(42, value.Value);
        Assert.Equal(1, value.Mode);
    }

    private sealed class SerializableValue : IVeilSerializable
    {
        public byte Value { get; private set; }
        public int Mode { get; private set; }

        public void Deserialize(VeilSerialization serializer, int mode)
        {
            serializer.ReadByte(out var value);
            Value = value;
            Mode = mode;
        }

        public void Serialize(VeilSerialization serializer, int mode) => throw new NotImplementedException();
    }
}
