using ExplorerBackend.Models.API;
using ExplorerBackend.Models.System;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Data;
using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.Services.Core;

public sealed class TransactionDecoderTests
{
    [Fact]
    public async Task DecodeTransactions_ResolvesInputsAndClassifiesTransactionTypes()
    {
        var utility = new UtilityService();
        var previousHash = new byte[32];
        previousHash[0] = 1;
        var previousId = utility.ToHexReversed(previousHash);
        var rawTransactions = new FakeRawTransactionsDataService
        {
            Results = new Dictionary<string, byte[]>
            {
                [previousId] = BuildTransaction(
                    [],
                    [BuildStandardOutput(250_000_000, PayToPubKeyHashScript())])
            }
        };
        var decoder = new TransactionsDecoder(rawTransactions, utility);
        var targets = new List<TxDecodeTarget>
        {
            new()
            {
                TxId = "spending",
                Data = BuildTransaction(
                    [BuildInput(previousHash, 0, [], 1)],
                    [
                        BuildStandardOutput(123_456, PayToPubKeyHashScript()),
                        BuildDataOutput((byte)DataOutputTypes.DO_FEE, 42)
                    ])
            },
            new()
            {
                TxId = "coinbase",
                Data = BuildTransaction(
                    [BuildInput(new byte[32], 0, [], 1)],
                    [BuildStandardOutput(1, PayToPubKeyHashScript())])
            },
            new()
            {
                TxId = "anonymous",
                Data = BuildTransaction(
                    [BuildInput(new byte[32], 0xffffffa0, [], 1, anonymous: true)],
                    [])
            },
            new()
            {
                TxId = "zerocoin",
                Data = BuildTransaction(
                    [BuildInput(new byte[32], 0, [(byte)opcodetype.OP_ZEROCOINSPEND], 42)],
                    [])
            },
            new() { TxId = "missing-data" }
        };

        var decoded = await decoder.DecodeTransactionsAsync(targets, blockHeight: 1, CancellationToken.None);

        Assert.NotNull(decoded);
        Assert.Equal(4, decoded.Count);
        Assert.Equal([previousId], rawTransactions.RequestedIds);

        var spending = Assert.Single(decoded, transaction => transaction.TxId == "spending");
        Assert.Equal(250_000_000, spending.Inputs![0].PrevOutAmount);
        Assert.Single(spending.Inputs[0].PrevOutAddresses!);
        Assert.Equal(2, spending.Outputs!.Count);
        Assert.Equal(txnouttype.TX_PUBKEYHASH, spending.Outputs[0].ScriptPubKeyType);
        Assert.Equal(42UL, spending.Outputs[1].CTFee);

        var coinbase = Assert.Single(decoded, transaction => transaction.TxId == "coinbase");
        Assert.True(coinbase.IsBasecoin);
        Assert.Equal(50L * (long)Constants.COIN, coinbase.Inputs![0].PrevOutAmount);
        Assert.True(coinbase.Outputs![0].IsCoinBase);

        var anonymous = Assert.Single(decoded, transaction => transaction.TxId == "anonymous");
        Assert.Equal(TxInType.ANON, anonymous.Inputs![0].Type);

        var zerocoin = Assert.Single(decoded, transaction => transaction.TxId == "zerocoin");
        Assert.Equal(TxInType.ZEROCOIN_SPEND, zerocoin.Inputs![0].Type);
        Assert.Equal(42L * (long)Constants.COIN, zerocoin.Inputs[0].PrevOutAmount);
    }

    [Fact]
    public async Task DecodeTransactions_LeavesUnknownPreviousOutputAmountsUnset()
    {
        var utility = new UtilityService();
        var previousHash = new byte[32];
        previousHash[0] = 2;
        var decoder = new TransactionsDecoder(new FakeRawTransactionsDataService(), utility);
        var target = new TxDecodeTarget
        {
            TxId = "spending",
            Data = BuildTransaction(
                [BuildInput(previousHash, 0, [], 1)],
                [BuildStandardOutput(1, [0x6a, 1, 0])])
        };

        var decoded = await decoder.DecodeTransactionsAsync([target], 100, CancellationToken.None);
        var transaction = Assert.Single(decoded!);
        var output = transaction.Outputs![0];

        Assert.Equal(0, transaction.Inputs![0].PrevOutAmount);
        Assert.True(output.IsOpreturn);
        Assert.Empty(output.Addresses!);
    }

    private static byte[] BuildTransaction(byte[][] inputs, byte[][] outputs)
    {
        var data = new List<byte> { 2, 0, 0 };
        data.AddRange(BitConverter.GetBytes(0u));
        WriteCompactSize(data, (ulong)inputs.Length);
        foreach (var input in inputs)
            data.AddRange(input);
        WriteCompactSize(data, (ulong)outputs.Length);
        foreach (var output in outputs)
            data.AddRange(output);
        return data.ToArray();
    }

    private static byte[] BuildInput(
        byte[] previousHash,
        uint outputIndex,
        byte[] script,
        uint sequence,
        bool anonymous = false)
    {
        var input = new List<byte>(previousHash);
        input.AddRange(BitConverter.GetBytes(outputIndex));
        WriteCompactSize(input, (ulong)script.Length);
        input.AddRange(script);
        input.AddRange(BitConverter.GetBytes(sequence));
        if (anonymous)
            WriteCompactSize(input, 0);
        return input.ToArray();
    }

    private static byte[] BuildStandardOutput(long amount, byte[] script)
    {
        var output = new List<byte> { (byte)OutputTypes.OUTPUT_STANDARD };
        output.AddRange(BitConverter.GetBytes(amount));
        WriteCompactSize(output, (ulong)script.Length);
        output.AddRange(script);
        return output.ToArray();
    }

    private static byte[] BuildDataOutput(byte marker, byte fee)
    {
        var output = new List<byte> { (byte)OutputTypes.OUTPUT_DATA };
        WriteCompactSize(output, 2);
        output.Add(marker);
        output.Add(fee);
        return output.ToArray();
    }

    private static byte[] PayToPubKeyHashScript() =>
        [0x76, 0xa9, 20, .. new byte[20], 0x88, 0xac];

    private static void WriteCompactSize(List<byte> data, ulong size)
    {
        Assert.True(size < 253);
        data.Add((byte)size);
    }

    private sealed class FakeRawTransactionsDataService : IRawTransactionsDataService
    {
        public Dictionary<string, byte[]>? Results { get; set; }
        public List<string> RequestedIds { get; } = [];

        public Task<byte[]?> GetTransactionByIdAsync(string txid, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public Task<Dictionary<string, byte[]>?> GetTransactionsByIdsAsync(
            List<string> txids,
            CancellationToken cancellationToken = default)
        {
            RequestedIds.AddRange(txids);
            return Task.FromResult(Results);
        }
    }
}
