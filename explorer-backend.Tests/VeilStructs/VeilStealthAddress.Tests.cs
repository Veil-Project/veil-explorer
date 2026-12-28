using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class VeilStealthAddressTests
{
    [Fact]
    public void FromRaw_ParsesCompressedKeysAndEmptyPrefix()
    {
        var data = new byte[70];
        data[0] = 1;
        data[34] = 1;
        data[68] = 1;

        var address = new VeilStealthAddress();

        Assert.Equal(0, address.FromRaw(data));
        Assert.Equal((uint)1, address.options);
        Assert.Equal((uint)0, address.prefix.number_bits);
        Assert.Equal((uint)0, address.prefix.bitfield);
        Assert.Same(data, address.RawData);
    }

    [Fact]
    public void FromRaw_RejectsInputShorterThanMinimum()
    {
        var address = new VeilStealthAddress();

        Assert.Equal(1, address.FromRaw(new byte[69]));
    }

    [Fact]
    public void FromRaw_RejectsIncompleteSpendKeyData()
    {
        var data = new byte[70];
        data[34] = 2;
        var address = new VeilStealthAddress();

        Assert.Equal(1, address.FromRaw(data));
    }
}
