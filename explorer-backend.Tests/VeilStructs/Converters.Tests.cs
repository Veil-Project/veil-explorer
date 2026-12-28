using ExplorerBackend.VeilStructs;
using NBitcoin;
using NBitcoin.DataEncoders;
using Xunit;
using VeilScript = ExplorerBackend.VeilStructs.Script;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class ConvertersTests
{
    [Fact]
    public void EncodeDestinationAndDecodeDestination_RoundTripSupportedAddressTypes()
    {
        var converter = new Converters();
        IDestination[] destinations =
        [
            new KeyId(new byte[20]),
            new ScriptId(Enumerable.Repeat((byte)1, 20).ToArray()),
            new WitKeyId(Enumerable.Repeat((byte)2, 20).ToArray()),
            new WitScriptId(Enumerable.Repeat((byte)3, 32).ToArray())
        ];

        foreach (var destination in destinations)
        {
            var encoded = Converters.EncodeDestination(destination);

            Assert.NotNull(converter.DecodeDestination(encoded));
        }
    }

    [Theory]
    [InlineData("mixed1QWERTY")]
    [InlineData("bv1invalid!")]
    [InlineData("1")]
    public void Decode_RejectsMalformedBech32Text(string input)
    {
        var decoded = new Converters().Decode(input);

        Assert.Null(decoded.Item1);
        Assert.Null(decoded.Item2);
    }

    [Fact]
    public void Decode_AcceptsOriginalChecksumForNonzeroFirstSymbol()
    {
        var encoder = new Bech32Encoder("sv"u8.ToArray());
        var data = new byte[] { 1, 5, 8, 21, 16 };

        var decoded = new Converters().Decode(encoder.EncodeRaw(data, Bech32EncodingType.BECH32));

        Assert.Equal("sv", decoded.Item1);
        Assert.Equal(data, decoded.Item2);
        Assert.Null(new Converters().Decode(encoder.EncodeRaw(data, Bech32EncodingType.BECH32M)).Item1);
    }

    [Fact]
    public void DecodeDestination_RejectsUnknownAddress()
    {
        Assert.Null(new Converters().DecodeDestination("invalid"));
    }

    [Theory]
    [InlineData(txnouttype.TX_SCRIPTHASH, true)]
    [InlineData(txnouttype.TX_WITNESS_V0_KEYHASH, true)]
    [InlineData(txnouttype.TX_WITNESS_V0_SCRIPTHASH, true)]
    [InlineData(txnouttype.TX_WITNESS_UNKNOWN, true)]
    [InlineData(txnouttype.TX_NULL_DATA, true)]
    [InlineData(txnouttype.TX_NONSTANDARD, false)]
    public void Solver_ClassifiesStandardScriptPatterns(txnouttype expectedType, bool expectedResult)
    {
        var script = expectedType switch
        {
            txnouttype.TX_SCRIPTHASH => new VeilScript { Hash = [0xa9, 0x14, .. new byte[20], 0x87] },
            txnouttype.TX_WITNESS_V0_KEYHASH => new VeilScript { Hash = [0x00, 20, .. new byte[20]] },
            txnouttype.TX_WITNESS_V0_SCRIPTHASH => new VeilScript { Hash = [0x00, 32, .. new byte[32]] },
            txnouttype.TX_WITNESS_UNKNOWN => new VeilScript { Hash = [0x51, 2, 42, 43] },
            txnouttype.TX_NULL_DATA => new VeilScript { Hash = [0x6a, 1, 42] },
            _ => new VeilScript { Hash = [0xac] }
        };
        var solutions = new List<byte[]>();

        var result = Converters.Solver(script, out var actualType, solutions);

        Assert.Equal(expectedResult, result);
        Assert.Equal(expectedType, actualType);
    }

    [Fact]
    public void Solver_ExtractsPubkeyHashAndMultisigSolutions()
    {
        var pubkeyHash = new VeilScript
        {
            Hash = [0x76, 0xa9, 20, .. new byte[20], 0x88, 0xac]
        };
        var pubkey = new byte[33];
        pubkey[0] = 2;
        var multisig = new VeilScript
        {
            Hash = [0x51, 33, .. pubkey, 0x51, 0xae]
        };

        Assert.True(Converters.Solver(pubkeyHash, out var pkhType, []));
        Assert.Equal(txnouttype.TX_PUBKEYHASH, pkhType);

        Assert.True(Converters.Solver(multisig, out var multisigType, []));
        Assert.Equal(txnouttype.TX_MULTISIG, multisigType);

        Assert.True(Converters.ExtractDestination(pubkeyHash, out var destination));
        Assert.IsType<KeyId>(destination);
    }

    [Fact]
    public void MatchPayToPubkey_AcceptsCompressedAndUncompressedKeyEncodings()
    {
        var compressedKey = new byte[33];
        compressedKey[0] = 2;
        var uncompressedKey = new byte[65];
        uncompressedKey[0] = 4;

        Assert.True(Converters.MatchPayToPubkey(
            new VeilScript { Hash = [33, .. compressedKey, 0xac] },
            out var parsedCompressedKey));
        Assert.Equal(compressedKey, parsedCompressedKey);

        Assert.True(Converters.MatchPayToPubkey(
            new VeilScript { Hash = [65, .. uncompressedKey, 0xac] },
            out var parsedUncompressedKey));
        Assert.Equal(uncompressedKey, parsedUncompressedKey);
    }

    [Fact]
    public void ExtractDestinations_HandlesMultisigAndRejectsDataScripts()
    {
        var publicKey = new byte[33];
        publicKey[0] = 2;
        var multisig = new VeilScript { Hash = [0x51, 33, .. publicKey, 0x51, 0xae] };
        var dataScript = new VeilScript { Hash = [0x6a, 1, 42] };
        var destinations = new List<IDestination>();

        Assert.True(Converters.ExtractDestinations(multisig, out var type, destinations, out var required));
        Assert.Equal(txnouttype.TX_MULTISIG, type);
        Assert.Equal(1, required);
        Assert.Single(destinations);

        Assert.False(Converters.ExtractDestinations(dataScript, out type, destinations, out required));
        Assert.Equal(txnouttype.TX_NULL_DATA, type);
        Assert.Empty(destinations);
    }

    [Fact]
    public void Solver_RecognizesZerocoinMintAndRejectsOversizedMintScript()
    {
        var mint = new VeilScript { Hash = [(byte)opcodetype.OP_ZEROCOINMINT, 0, 1, 2] };
        var oversizedMint = new VeilScript
        {
            Hash = [(byte)opcodetype.OP_ZEROCOINMINT, 0, .. new byte[149]]
        };

        Assert.True(Converters.Solver(mint, out var type, []));
        Assert.Equal(txnouttype.TX_ZEROCOINMINT, type);
        Assert.False(Converters.Solver(oversizedMint, out _, []));
    }

    [Fact]
    public void ExtractDestinations_ReturnsRequiredCountForSingleDestination()
    {
        var script = new VeilScript
        {
            Hash = [0x76, 0xa9, 20, .. new byte[20], 0x88, 0xac]
        };
        var addresses = new List<IDestination>();

        var result = Converters.ExtractDestinations(script, out var type, addresses, out var required);

        Assert.True(result);
        Assert.Equal(txnouttype.TX_PUBKEYHASH, type);
        Assert.Equal(1, required);
        Assert.Single(addresses);
    }
}
