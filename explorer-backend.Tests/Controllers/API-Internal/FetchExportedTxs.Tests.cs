using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExplorerBackend.Tests.Controllers.API_Internal;

public sealed class FetchExportedTxsTests
{
    [Fact]
    public void GetChecksAccessKeyAndFileBeforeReturningSpreadsheet()
    {
        var controller = new FetchExportedTxs(
            Options.Create(new ServerConfig { InternalAccessKey = "secret" }));
        var internalId = DateTime.UtcNow.Ticks;
        var fullPath = Path.GetFullPath($"./data/export-txs-{internalId}.xlsx");
        var directory = Path.GetDirectoryName(fullPath)!;
        var createdDirectory = !Directory.Exists(directory);

        try
        {
            var denied = Assert.IsType<ObjectResult>(controller.Get("wrong", internalId));
            Assert.Equal(StatusCodes.Status400BadRequest, denied.StatusCode);

            var missing = Assert.IsType<ObjectResult>(controller.Get("secret", internalId));
            Assert.Equal(StatusCodes.Status400BadRequest, missing.StatusCode);

            Directory.CreateDirectory(directory);
            var payload = new byte[] { 1, 2, 3 };
            File.WriteAllBytes(fullPath, payload);

            var file = Assert.IsType<FileContentResult>(controller.Get("secret", internalId));
            Assert.Equal(payload, file.FileContents);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);
        }
        finally
        {
            if (File.Exists(fullPath))
                File.Delete(fullPath);
            if (createdDirectory && Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
        }
    }
}
