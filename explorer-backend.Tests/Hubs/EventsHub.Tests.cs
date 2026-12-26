using System.Security.Claims;
using ExplorerBackend.Hubs;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Xunit;

namespace ExplorerBackend.Tests.Hubs;

public sealed class EventsHubTests
{
    [Fact]
    public async Task OnConnectedAsync_AddsConnectionToBothGroupsAndSendsCurrentState()
    {
        var chainInfo = new ChaininfoSingleton
        {
            CurrentSyncedBlock = 42,
            CurrentChainAlgoStats = new GetChainalgoStatsResult(),
            CurrentChainInfo = new GetBlockchainInfoResult()
        };
        var groups = new RecordingGroupManager();
        var clients = new RecordingHubClients();
        var hub = CreateHub(new EventsHub(chainInfo), clients, groups);

        await hub.OnConnectedAsync();

        Assert.Equal(
            [EventsHub.BackgroundDataChannel, EventsHub.BlocksDataChannel],
            groups.AddedGroups);
        Assert.Collection(
            clients.Messages,
            message =>
            {
                Assert.Equal("backgroundInfoUpdated", message.Method);
                Assert.Equal(42, message.Arguments[0]);
                Assert.Same(chainInfo.CurrentChainAlgoStats, message.Arguments[1]);
            },
            message =>
            {
                Assert.Equal("blockchainInfoUpdated", message.Method);
                Assert.Same(chainInfo.CurrentChainInfo, message.Arguments[0]);
            });
    }

    [Fact]
    public async Task OnConnectedAsync_SkipsUnavailableInitialState()
    {
        var groups = new RecordingGroupManager();
        var clients = new RecordingHubClients();
        var hub = CreateHub(new EventsHub(new ChaininfoSingleton()), clients, groups);

        await hub.OnConnectedAsync();

        Assert.Equal(2, groups.AddedGroups.Count);
        Assert.Empty(clients.Messages);
    }

    private static EventsHub CreateHub(
        EventsHub hub,
        RecordingHubClients clients,
        RecordingGroupManager groups)
    {
        hub.Context = new TestHubCallerContext();
        hub.Clients = clients;
        hub.Groups = groups;
        return hub;
    }
}

internal sealed class TestHubCallerContext : HubCallerContext
{
    public override string ConnectionId => "connection";
    public override string? UserIdentifier => null;
    public override ClaimsPrincipal? User => null;
    public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
    public override CancellationToken ConnectionAborted => CancellationToken.None;
    public override IFeatureCollection Features { get; } = new FeatureCollection();
    public override void Abort() { }
}

internal sealed class RecordingGroupManager : IGroupManager
{
    public List<string> AddedGroups { get; } = [];

    public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
    {
        AddedGroups.Add(groupName);
        return Task.CompletedTask;
    }

    public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

internal sealed class RecordingHubClients : IHubCallerClients, IHubClients
{
    public List<RecordedHubMessage> Messages { get; } = [];
    public IClientProxy Caller { get; }
    public IClientProxy All => Caller;
    public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Caller;
    public IClientProxy Client(string connectionId) => Caller;
    public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Caller;
    public IClientProxy Group(string groupName) => Caller;
    public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Caller;
    public IClientProxy Groups(IReadOnlyList<string> groupNames) => Caller;
    public IClientProxy Others => Caller;
    public IClientProxy OthersInGroup(string groupName) => Caller;
    public IClientProxy User(string userId) => Caller;
    public IClientProxy Users(IReadOnlyList<string> userIds) => Caller;

    public RecordingHubClients(Action? onSend = null)
    {
        Caller = new RecordingClientProxy(Messages, onSend);
    }
}

internal sealed class RecordingClientProxy(List<RecordedHubMessage> messages, Action? onSend = null) : IClientProxy
{
    public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
    {
        messages.Add(new RecordedHubMessage(method, args));
        onSend?.Invoke();
        return Task.CompletedTask;
    }
}

internal sealed record RecordedHubMessage(string Method, object?[] Arguments);
