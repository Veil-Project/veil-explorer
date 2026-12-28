using ExplorerBackend.Services.Core;
using Xunit;

namespace ExplorerBackend.Tests.Services.Core;

public sealed class UtilityServiceTests
{
    private readonly UtilityService _service = new();

    [Theory]
    [InlineData("a0B1", true)]
    [InlineData("abc", false)]
    [InlineData("xyz0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void VerifyHex_ValidatesEvenLengthHex(string? value, bool expected) =>
        Assert.Equal(expected, _service.VerifyHex(value));

    [Theory]
    [InlineData("0", true)]
    [InlineData("123456", true)]
    [InlineData("01", false)]
    [InlineData("-1", false)]
    [InlineData("1.0", false)]
    [InlineData(null, false)]
    public void IsNumeric_ValidatesUnsignedIntegerStrings(string? value, bool expected) =>
        Assert.Equal(expected, _service.IsNumeric(value));

    [Fact]
    public void CleanupAddress_RemovesCharactersOutsideAllowedSet()
    {
        Assert.Equal("Veil&=abc09", _service.CleanupAddress("Veil !@#$%&=abc09"));
    }

    [Theory]
    [InlineData(34, true)]
    [InlineData(42, true)]
    [InlineData(103, true)]
    [InlineData(121, true)]
    [InlineData(33, false)]
    [InlineData(43, false)]
    public void VerifyAddress_AcceptsOnlySupportedLengths(int length, bool expected) =>
        Assert.Equal(expected, _service.VerifyAddress(new string('a', length)));

    [Fact]
    public void HexConversions_RoundTripAndReverseBytes()
    {
        var bytes = _service.HexToByteArray("00a1ff");

        Assert.Equal("00a1ff", _service.ToHex(bytes));
        Assert.Equal("ffa100", _service.ToHexReversed(bytes));
    }
}
