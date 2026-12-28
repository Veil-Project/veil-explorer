using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class VeilWitnessUnknownTests
{
    [Fact]
    public void ExposesWitnessDataAndEmptyScriptPubKey()
    {
        var witness = new VeilWitnessUnknown { version = 2, program = [1, 2, 3] };

        Assert.Equal(2, witness.version);
        Assert.Equal(new byte[] { 1, 2, 3 }, witness.program);
        Assert.Empty(witness.ScriptPubKey.ToBytes());
    }
}
