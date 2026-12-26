using ExplorerBackend.Configs;
using ExplorerBackend.Hubs;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Data;
using ExplorerBackend.Tests.Controllers;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExplorerBackend.Tests.Hubs;

public sealed class InternalHubTests
{
    [Fact]
    public async Task FetchBasecoinTxs_RejectsWrongAccessKey()
    {
        var clients = new RecordingHubClients();
        var transactions = new FakeTransactionsDataService();
        var utility = new FakeUtilityService();
        var hub = CreateHub(transactions, utility, clients);

        await hub.FetchBasecoinTxs("wrong", ["address"]);

        AssertErrorMessage(clients, "Error: Wrong access key");
        Assert.False(utility.VerifyAddressCalled);
        Assert.Null(transactions.GetForBlock);
    }

    [Fact]
    public async Task FetchBasecoinTxs_RejectsInvalidAddress()
    {
        var clients = new RecordingHubClients();
        var transactions = new FakeTransactionsDataService();
        var utility = new FakeUtilityService { IsAddressValid = false };
        var hub = CreateHub(transactions, utility, clients);

        await hub.FetchBasecoinTxs("secret", ["invalid"]);

        AssertErrorMessage(clients, "Error: invalid address: invalid");
        Assert.Null(transactions.GetForBlock);
    }

    [Fact]
    public async Task FetchBasecoinTxs_RejectsEmptyAddressList()
    {
        var clients = new RecordingHubClients();
        var transactions = new FakeTransactionsDataService();
        var hub = CreateHub(transactions, new FakeUtilityService(), clients);

        await hub.FetchBasecoinTxs("secret", []);

        AssertErrorMessage(clients, "Error: please specify at least 1 address");
        Assert.Null(transactions.GetForBlock);
    }

    [Fact]
    public async Task FetchBasecoinTxs_RestoresExportTaskCountWhenTransactionFetchFails()
    {
        var clients = new RecordingHubClients();
        var transactions = new FakeTransactionsDataService
        {
            GetForBlock = (_, _, _, _, _) => throw new InvalidOperationException("test failure")
        };
        var internalState = new InternalSingleton();
        var hub = CreateHub(transactions, new FakeUtilityService(), clients, internalState, syncedBlock: 1);

        await hub.FetchBasecoinTxs("secret", ["valid"]);

        Assert.Equal(0, internalState.ActiveExportTasks);
        Assert.Contains(clients.Messages, message => message.Method == "dllink");
    }

    [Fact]
    public async Task FetchBasecoinTxs_WritesExportAndReportsProgress()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"internal-hub-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tempDirectory, "data"));
        var originalDirectory = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(tempDirectory);
            var transactions = new FakeTransactionsDataService
            {
                GetForBlock = (height, _, _, _, _) => Task.FromResult<List<TransactionExtended>?>(
                    height == 1
                        ? [new TransactionExtended { txid_hex = "tx-1", data = [] }]
                        : null)
            };
            var decoder = new FakeTransactionDecoder
            {
                Decode = (_, _, _) => Task.FromResult<List<TransactionSimpleDecoded>?>([
                    new TransactionSimpleDecoded
                    {
                        TxId = "tx-1",
                        Inputs = [new TxVinSimpleDecoded
                        {
                            PrevOutAddresses = ["valid", "not-requested"],
                            PrevOutAmount = 250_000_000
                        }],
                        Outputs = [new TxVoutSimpleDecoded
                        {
                            Addresses = ["valid", "other"],
                            Amount = 125_000_000
                        }]
                    }
                ])
            };
            var clients = new RecordingHubClients();
            var internalState = new InternalSingleton();
            var hub = CreateHub(transactions, new FakeUtilityService(), clients, internalState, syncedBlock: 1_001, decoder);

            await hub.FetchBasecoinTxs("secret", ["valid", "other"]);

            Assert.Equal(0, internalState.ActiveExportTasks);
            Assert.Contains(clients.Messages, message => message.Method == "dllink");
            Assert.Contains(clients.Messages, message => message.Method == "progress");
            Assert.Single(Directory.GetFiles(Path.Combine(tempDirectory, "data"), "*.xlsx"));
        }
        finally
        {
            Directory.SetCurrentDirectory(originalDirectory);
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    private static InternalHub CreateHub(
        ITransactionsDataService transactions,
        IUtilityService utility,
        RecordingHubClients clients,
        InternalSingleton? internalState = null,
        int syncedBlock = 0,
        ITransactionDecoder? decoder = null)
    {
        var hub = new InternalHub(
            NullLogger<EventsHub>.Instance,
            new ChaininfoSingleton { CurrentSyncedBlock = syncedBlock },
            internalState ?? new InternalSingleton(),
            Options.Create(new ServerConfig { InternalAccessKey = "secret" }),
            transactions,
            decoder ?? new FakeTransactionDecoder(),
            utility);

        hub.Context = new TestHubCallerContext();
        hub.Clients = clients;
        hub.Groups = new RecordingGroupManager();
        return hub;
    }

    private static void AssertErrorMessage(RecordingHubClients clients, string expectedMessage)
    {
        var message = Assert.Single(clients.Messages);
        Assert.Equal("error", message.Method);
        Assert.Equal(expectedMessage, message.Arguments[0]);
    }
}

internal sealed class FakeUtilityService : IUtilityService
{
    public bool IsAddressValid { get; set; } = true;
    public bool VerifyAddressCalled { get; private set; }

    public bool VerifyHex(string? hex) => false;
    public bool IsNumeric(string? val) => false;
    public bool VerifyAddress(string? val)
    {
        VerifyAddressCalled = true;
        return IsAddressValid;
    }

    public string CleanupAddress(string? val) => val ?? string.Empty;
    public byte[] HexToByteArray(string hex) => [];
    public string ToHex(byte[] val) => string.Empty;
    public string ToHexReversed(byte[] val) => string.Empty;
}
