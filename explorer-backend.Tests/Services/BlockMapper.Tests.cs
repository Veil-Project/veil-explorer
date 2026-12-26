using System.Text.Json;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services;
using Xunit;

namespace ExplorerBackend.Tests.Services;

public sealed class BlockMapperTests
{
    [Theory]
    [InlineData("Proof-of-Work (X16RT)", BlockType.POW_X16RT)]
    [InlineData("Proof-of-work (ProgPow)", BlockType.POW_ProgPow)]
    [InlineData("Proof-of-work (RandomX)", BlockType.POW_RandomX)]
    [InlineData("Proof-of-work (Sha256D)", BlockType.POW_Sha256D)]
    [InlineData("Proof-of-Stake", BlockType.POS)]
    [InlineData("unknown", BlockType.UNKNOWN)]
    public void GetBlockType_MapsKnownConsensusNames(string proofType, BlockType expected) =>
        Assert.Equal(expected, BlockMapper.GetBlockType(proofType));

    [Fact]
    public void ToDataBlock_MapsBlockFieldsAndSupportsBothTransactionShapes()
    {
        using var txDocument = JsonDocument.Parse(
            """["txid-string",{"txid":"txid-object","hex":"00"}]""");
        var source = new GetBlockResult
        {
            Hash = "blockhash",
            Height = 123,
            Proof_type = "Proof-of-Stake",
            Time = 456,
            Size = 789,
            Tx = [txDocument.RootElement[0], txDocument.RootElement[1]]
        };

        var result = BlockMapper.ToDataBlock(source, isSynced: true);

        Assert.Equal("blockhash", result.hash_hex);
        Assert.Equal(123, result.height);
        Assert.Equal(BlockType.POS, result.proof_type);
        Assert.Equal(456, result.time);
        Assert.Equal(789, result.size);
        Assert.Equal(2, result.txnCount);
        Assert.True(result.synced);
        Assert.Collection(result.tx!,
            tx => Assert.Equal("txid-string", tx.txid),
            tx =>
            {
                Assert.Equal("txid-object", tx.txid);
                Assert.Equal("00", tx.hex);
            });
    }

    [Fact]
    public void ToDataBlock_DefaultsToUnknownForMissingProofType()
    {
        var result = BlockMapper.ToDataBlock(new GetBlockResult());

        Assert.Equal(BlockType.UNKNOWN, result.proof_type);
        Assert.Equal(0, result.txnCount);
        Assert.False(result.synced);
    }
}
