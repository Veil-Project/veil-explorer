using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class VeilTransactionTests
{
    [Theory]
    [InlineData(opcodetype.OP_0, 0)]
    [InlineData(opcodetype.OP_1, 1)]
    [InlineData(opcodetype.OP_16, 16)]
    public void DecodeOP_N_ReturnsSmallInteger(opcodetype opcode, int expected)
    {
        Assert.Equal(expected, Script.DecodeOP_N(opcode));
    }

    [Fact]
    public void DecodeOP_N_RejectsNonSmallIntegerOpcode()
    {
        Assert.Throws<Exception>(() => Script.DecodeOP_N(opcodetype.OP_NOP));
    }

    [Fact]
    public void GetOp_AdvancesPastPushDataAndReturnsFollowingOpcode()
    {
        var script = new Script { Hash = [3, 10, 20, 30, (byte)opcodetype.OP_CHECKSIG] };
        var position = 0;

        var pushOpcode = opcodetype.OP_0;
        Assert.True(script.GetOp(ref position, ref pushOpcode, out var data));
        Assert.Equal((opcodetype)3, pushOpcode);
        Assert.Equal(new byte[] { 10, 20, 30 }, data);
        Assert.Equal(4, position);

        Assert.True(script.GetOp(ref position, out var nextOpcode));
        Assert.Equal(opcodetype.OP_CHECKSIG, nextOpcode);
        Assert.Equal(5, position);
    }

    [Theory]
    [InlineData(new byte[] { 0x4c, 2, 7, 8 }, 4)]
    [InlineData(new byte[] { 0x4d, 2, 0, 7, 8 }, 5)]
    [InlineData(new byte[] { 0x4e, 2, 0, 0, 0, 7, 8 }, 7)]
    public void GetOp_ReadsExtendedPushDataAndAdvancesPosition(byte[] encoded, int expectedPosition)
    {
        var script = new Script { Hash = encoded };
        var position = 0;

        var opcode = opcodetype.OP_0;
        Assert.True(script.GetOp(ref position, ref opcode, out var data));

        Assert.Equal(new byte[] { 7, 8 }, data);
        Assert.Equal(expectedPosition, position);
    }

    [Fact]
    public void GetOp_RejectsTruncatedPushDataWithoutAdvancingPosition()
    {
        var script = new Script { Hash = [3, 10, 20] };
        var position = 0;

        Assert.False(script.GetOp(ref position, out _));

        Assert.Equal(0, position);
    }

    [Fact]
    public void ScriptPredicatesRecognizeWitnessAndZerocoinScripts()
    {
        var witness = new Script { Hash = [ (byte)opcodetype.OP_1, 2, 42, 43 ] };
        var spend = new Script { Hash = [ (byte)opcodetype.OP_ZEROCOINSPEND, 1 ] };
        var empty = new Script { Hash = [0, 0] };

        Assert.True(witness.IsWitnessProgram(out var version, out var program));
        Assert.Equal(1, version);
        Assert.Equal(new byte[] { 42, 43 }, program);
        Assert.True(spend.IsZerocoinSpend());
        Assert.False(spend.IsZerocoinMint());
        Assert.True(empty.Empty());
        Assert.False(empty.IsZerocoinSpend());
    }

    [Fact]
    public void IsPushOnlyRejectsExecutionOpcodes()
    {
        var pushOnly = new Script { Hash = [1, 42, (byte)opcodetype.OP_1] };
        var executable = new Script { Hash = [(byte)opcodetype.OP_CHECKSIG] };

        Assert.True(pushOnly.IsPushOnly(0));
        Assert.False(executable.IsPushOnly(0));
    }

    [Fact]
    public void TransactionClassifiesBasecoinAndZerocoinSpend()
    {
        var basecoin = new VeilTransaction
        {
            TxIn = [new VeilTxIn { PrevOut = new OutPoint { Hash = VeilTransaction.ZEROHASH } }],
        };
        var spend = new VeilTransaction
        {
            TxIn = [new VeilTxIn { Script = new Script { Hash = [(byte)opcodetype.OP_ZEROCOINSPEND] } }],
        };

        Assert.True(basecoin.IsBasecoin());
        Assert.False(basecoin.IsZerocoinSpend());
        Assert.True(spend.IsZerocoinSpend());
        Assert.False(spend.IsBasecoin());
    }

    [Fact]
    public void Deserialize_ReadsInputOutputWitnessAndDataOutputVariants()
    {
        var transaction = new VeilTransaction();

        transaction.Deserialize(new VeilSerialization(CreateTransactionBytes()), mode: 0);

        Assert.Equal(2, transaction.Version);
        Assert.Equal(123u, transaction.LockTime);
        Assert.Equal(3, transaction.TxIn!.Count);
        Assert.True(transaction.TxIn[0].IsZerocoinSpend());
        Assert.Equal(42L * (long)Constants.COIN, transaction.TxIn[0].ZeroCoinSpend);
        Assert.True(transaction.TxIn[1].IsAnonInput());
        Assert.NotNull(transaction.TxIn[1].ScriptData);
        Assert.All(transaction.TxIn, input => Assert.NotNull(input.ScriptWitness));
        Assert.Collection(
            transaction.TxOut!,
            output => Assert.Equal(OutputTypes.OUTPUT_STANDARD, output.OutputType),
            output => Assert.Equal(OutputTypes.OUTPUT_CT, output.OutputType),
            output => Assert.Equal(OutputTypes.OUTPUT_RINGCT, output.OutputType),
            output =>
            {
                var dataOutput = Assert.IsType<VeilTxOutData>(output);
                Assert.Equal(42UL, dataOutput.CTFee);
            });
    }

    [Fact]
    public void IsCoinStake_RequiresSpendInputAndLeadingEmptyOutput()
    {
        var transaction = new VeilTransaction
        {
            TxIn = [new VeilTxIn { Script = new Script { Hash = [(byte)opcodetype.OP_ZEROCOINSPEND] } }],
            TxOut = [new VeilTxOut(), new VeilTxOut { Amount = 1 }]
        };

        Assert.True(transaction.IsCoinStake());
        Assert.False(new VeilTransaction { TxIn = [] }.IsCoinStake());
    }

    [Fact]
    public void GetAddresses_ExtractsStandardOutputDestination()
    {
        var script = new Script
        {
            Hash = [0x76, 0xa9, 20, .. new byte[20], 0x88, 0xac]
        };
        var output = new VeilTxOutStandard { ScriptPubKey = script };

        Assert.Single(output.GetAddresses());
    }

    [Fact]
    public void TxOutputIsEmptyOnlyWhenAmountAndScriptAreEmpty()
    {
        Assert.True(new VeilTxOut().IsEmpty());
        Assert.False(new VeilTxOut { Amount = 1 }.IsEmpty());
        Assert.False(new VeilTxOut { ScriptPubKey = new Script { Hash = [1] } }.IsEmpty());
    }

    private static byte[] CreateTransactionBytes()
    {
        var data = new List<byte> { 2, 0, 1 };
        data.AddRange(BitConverter.GetBytes(123u));
        WriteCompactSize(data, 3);

        WriteInput(data, outputIndex: 1, [(byte)opcodetype.OP_ZEROCOINSPEND], sequence: 42);
        WriteInput(data, outputIndex: 0xffffffa0, [], sequence: 1, anonymous: true);
        WriteInput(data, outputIndex: 2, [], sequence: 1);

        WriteCompactSize(data, 4);
        data.Add((byte)OutputTypes.OUTPUT_STANDARD);
        data.AddRange(BitConverter.GetBytes(500L));
        WriteCompactSize(data, 1);
        data.Add((byte)opcodetype.OP_CHECKSIG);

        data.Add((byte)OutputTypes.OUTPUT_CT);
        data.AddRange(new byte[33]);
        WriteCompactSize(data, 1);
        data.Add(42);
        WriteCompactSize(data, 1);
        data.Add((byte)opcodetype.OP_CHECKSIG);
        WriteCompactSize(data, 1);
        data.Add(43);

        data.Add((byte)OutputTypes.OUTPUT_RINGCT);
        data.AddRange(new byte[33]);
        data.AddRange(new byte[33]);
        WriteCompactSize(data, 1);
        data.Add(44);
        WriteCompactSize(data, 1);
        data.Add(45);

        data.Add((byte)OutputTypes.OUTPUT_DATA);
        WriteCompactSize(data, 2);
        data.Add((byte)DataOutputTypes.DO_FEE);
        data.Add(42);

        for (var index = 0; index < 3; index++)
        {
            WriteCompactSize(data, 1);
            WriteCompactSize(data, 2);
            data.AddRange([1, 2]);
        }

        return data.ToArray();
    }

    private static void WriteInput(
        List<byte> data,
        uint outputIndex,
        byte[] script,
        uint sequence,
        bool anonymous = false)
    {
        data.AddRange(new byte[32]);
        data.AddRange(BitConverter.GetBytes(outputIndex));
        WriteCompactSize(data, (ulong)script.Length);
        data.AddRange(script);
        data.AddRange(BitConverter.GetBytes(sequence));
        if (anonymous)
            WriteCompactSize(data, 0);
    }

    private static void WriteCompactSize(List<byte> data, ulong size)
    {
        Assert.True(size < 253);
        data.Add((byte)size);
    }
}
