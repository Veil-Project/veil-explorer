using System.Text;
using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class VeilChainParamsTests
{
    [Fact]
    public void ConstructorInitializesMainnetPrefixesAndBech32HumanReadableParts()
    {
        var parameters = new VeilChainParams();

        Assert.Equal(new byte[] { 1, 70 }, parameters.Base58Prefix(Base58Type.PUBKEY_ADDRESS));
        Assert.Equal(new byte[] { 1, 5 }, parameters.Base58Prefix(Base58Type.SCRIPT_ADDRESS));
        Assert.Equal(Encoding.ASCII.GetBytes("sv"), parameters.Bech32Prefix(Base58Type.STEALTH_ADDRESS));
        Assert.Equal(Encoding.ASCII.GetBytes("bv"), parameters.Bech32Prefix(Base58Type.BASE_ADDRESS));
        Assert.Equal("sv", parameters.Bech32HRPStealth());
        Assert.Equal("bv", parameters.Bech32HRPBase());
    }
}
