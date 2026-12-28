using Npgsql;
using NpgsqlTypes;
using ExplorerBackend.Services.Core;

namespace ExplorerBackend.Persistence;

public class BaseRepository(IUtilityService utilityService)
{
    private readonly IUtilityService _utilityService = utilityService;

    protected void AddHexParameter(NpgsqlCommand command, string name, string? hexInput)
    {
        var value = TransformHexToByteArray(hexInput);
        command.Parameters.Add(name, NpgsqlDbType.Bytea).Value = (object?)value ?? DBNull.Value;
    }

    protected byte[]? TransformHexToByteArray(string? hexInput)
    {
        if (string.IsNullOrEmpty(hexInput)) return null;
        if (!_utilityService.VerifyHex(hexInput)) throw new Exception("invalid HEX value");

        return Convert.FromHexString(hexInput);
    }

    protected static void AddDoubleAsByteaParameter(NpgsqlCommand command, string name, double value) =>
        command.Parameters.Add(name, NpgsqlDbType.Bytea).Value = BitConverter.GetBytes(value);

    protected async Task<double> ReadDoubleFromByteaAsync(NpgsqlDataReader reader, int ordinal, CancellationToken cancellationToken = default)
    {
        if (await reader.IsDBNullAsync(ordinal, cancellationToken)) return 0;

        var hash_array = await ReadByteaAsync(reader, ordinal, cancellationToken);
        if (hash_array == null) return 0;

        return BitConverter.ToDouble(hash_array, 0);
    }

    protected async Task<byte[]?> ReadByteaAsync(NpgsqlDataReader reader, int ordinal, CancellationToken cancellationToken = default)
    {
        if (await reader.IsDBNullAsync(ordinal, cancellationToken)) return null;
        long hash_size = reader.GetBytes(ordinal, 0, null, 0, 0);
        var hash_array = new byte[hash_size];
        reader.GetBytes(ordinal, 0, hash_array, 0, (int)hash_size);

        return hash_array;
    }

    protected async Task<string?> ReadHexFromByteaAsync(NpgsqlDataReader reader, int ordinal, CancellationToken cancellationToken = default)
    {
        var hash_array = await ReadByteaAsync(reader, ordinal, cancellationToken);
        if (hash_array == null) return null;

        return BitConverter.ToString(hash_array).Replace("-", "").ToLowerInvariant();
    }
}