using ExplorerBackend.Persistence;
using ExplorerBackend.Services.Core;
using Npgsql;
using Xunit;

namespace ExplorerBackend.Tests.Persistence;

public sealed class BaseRepositoryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void AddHexParameter_UsesDatabaseNullForMissingInput(string? input)
    {
        var repository = new TestRepository(new HexValidationService());

        Assert.Same(DBNull.Value, repository.HexParameterForTest(input));
    }

    [Fact]
    public void AddHexParameter_ConvertsValidatedHexToBytes()
    {
        var repository = new TestRepository(new HexValidationService { IsValid = true });

        Assert.Equal(new byte[] { 0xa1, 0xb2 }, repository.HexParameterForTest("a1B2"));
    }

    [Fact]
    public void AddHexParameter_RejectsInvalidHex()
    {
        var repository = new TestRepository(new HexValidationService { IsValid = false });

        var exception = Assert.Throws<Exception>(() => repository.HexParameterForTest("invalid"));

        Assert.Equal("invalid HEX value", exception.Message);
    }

    [Fact]
    public void AddDoubleAsByteaParameter_UsesPlatformByteOrder()
    {
        var repository = new TestRepository(new HexValidationService { IsValid = true });

        Assert.Equal(BitConverter.GetBytes(1.0d), repository.DoubleParameterForTest(1.0d));
    }

    private sealed class TestRepository(IUtilityService utilityService) : BaseRepository(utilityService)
    {
        public object? HexParameterForTest(string? input)
        {
            using var command = new NpgsqlCommand();
            AddHexParameter(command, "value", input);
            return command.Parameters["value"].Value;
        }

        public object? DoubleParameterForTest(double input)
        {
            using var command = new NpgsqlCommand();
            AddDoubleAsByteaParameter(command, "value", input);
            return command.Parameters["value"].Value;
        }
    }

    private sealed class HexValidationService : IUtilityService
    {
        public bool IsValid { get; set; }

        public bool VerifyHex(string? hex) => IsValid;
        public bool IsNumeric(string? val) => false;
        public bool VerifyAddress(string? val) => false;
        public string CleanupAddress(string? val) => val ?? string.Empty;
        public byte[] HexToByteArray(string hex) => [];
        public string ToHex(byte[] val) => string.Empty;
        public string ToHexReversed(byte[] val) => string.Empty;
    }
}
