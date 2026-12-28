using ExplorerBackend.VeilStructs;
using NBitcoin;
using NBitcoin.DataEncoders;
using Xunit;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class VeilAddressTests
{
    [Fact]
    public void ValidateAddress_ReturnsInvalidForUnrecognizedText()
    {
        var result = VeilAddress.ValidateAddress("not-an-address");

        Assert.False(result.isvalid);
        Assert.Null(result.address);
    }

    [Fact]
    public void ValidateAddress_ReturnsCanonicalBase58AddressAndScriptForKeyHash()
    {
        var original = Converters.EncodeDestination(new NBitcoin.KeyId(new NBitcoin.uint160(new byte[20])));

        var result = VeilAddress.ValidateAddress(original);

        Assert.True(result.isvalid);
        Assert.Equal(original, result.address);
        Assert.NotNull(result.scriptPubKey);
        Assert.False(result.isscript);
        Assert.False(result.iswitness);
    }

    [Fact]
    public void ValidateAddress_ClassifiesScriptAndWitnessAddresses()
    {
        var addresses = new[]
        {
            (Converters.EncodeDestination(new ScriptId(new byte[20])), (bool?)true, false, 0),
            (Converters.EncodeDestination(new WitKeyId(new byte[20])), (bool?)false, true, 0),
            (Converters.EncodeDestination(new WitScriptId(new byte[32])), (bool?)false, true, 0),
            (new Bech32Encoder("bv"u8.ToArray()).EncodeRaw([1, 5, 8, 21, 16], Bech32EncodingType.BECH32), (bool?)false, true, 1)
        };

        foreach (var (address, isScript, isWitness, witnessVersion) in addresses)
        {
            var result = VeilAddress.ValidateAddress(address);

            Assert.True(result.isvalid, address);
            Assert.Equal(address, result.address);
            Assert.Equal(isScript, result.isscript);
            Assert.Equal(isWitness, result.iswitness);
            if (isWitness)
                Assert.Equal(witnessVersion, result.witness_version);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    public void ValidateAddress_UsesOriginalBech32ForLaterWitnessVersions(int version)
    {
        var encoder = new Bech32Encoder("bv"u8.ToArray());
        var address = encoder.EncodeRaw([(byte)version, 5, 8, 21, 16], Bech32EncodingType.BECH32);
        var result = VeilAddress.ValidateAddress(address);

        Assert.True(result.isvalid);
        Assert.Equal(address, result.address);
        Assert.Equal(version, result.witness_version);
        Assert.False(VeilAddress.ValidateAddress(encoder.Encode((byte)version, [42, 43])).isvalid);
    }

    [Fact]
    public void ValidateAddress_IdentifiesStealthAddressAndPrefix()
    {
        var rawData = new byte[70];
        rawData[0] = 1;
        rawData[34] = 1;
        rawData[68] = 1;
        var stealthAddress = new VeilStealthAddress();
        Assert.Equal(0, stealthAddress.FromRaw(rawData));
        var encodedData = new byte[71];
        encodedData[0] = new VeilChainParams().Base58Prefix(ExplorerBackend.VeilStructs.Base58Type.STEALTH_ADDRESS)[0];
        rawData.CopyTo(encodedData, 1);
        var address = new Base58CheckEncoder().EncodeData(encodedData);

        var result = VeilAddress.ValidateAddress(address);

        Assert.True(result.isvalid);
        Assert.True(result.isstealthaddress);
        Assert.Equal(0u, result.prefix_num_bits);
        Assert.Null(result.scriptPubKey);
    }
}
