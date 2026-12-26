using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class VeilPubKeyTests
{
    [Theory]
    [InlineData(2, 33)]
    [InlineData(3, 33)]
    [InlineData(4, 65)]
    [InlineData(6, 65)]
    [InlineData(7, 65)]
    [InlineData(5, 0)]
    public void GetLen_UsesSupportedPublicKeyHeaders(byte header, uint expectedLength)
    {
        Assert.Equal(expectedLength, VeilPubKey.GetLen(header));
    }

    [Theory]
    [InlineData(2, 33, true)]
    [InlineData(4, 65, true)]
    [InlineData(2, 65, false)]
    [InlineData(0, 0, false)]
    public void ValidSize_RequiresHeaderAndMatchingLength(byte header, int length, bool expected)
    {
        var key = new byte[length];
        if (length > 0)
            key[0] = header;

        Assert.Equal(expected, VeilPubKey.ValidSize(key));
    }

    [Fact]
    public void GetID_ReturnsConsistentHashForTheKeyBytes()
    {
        var key = new byte[33];
        key[0] = 2;

        Assert.Equal(new VeilPubKey(key).GetID(), new VeilPubKey(key.ToArray()).GetID());
    }
}
