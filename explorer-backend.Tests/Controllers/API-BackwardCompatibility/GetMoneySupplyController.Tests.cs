using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExplorerBackend.Tests.Controllers.API_BackwardCompatibility;

public sealed class GetMoneySupplyControllerTests
{
    [Fact]
    public void GetConvertsCoinsAndSubtractsTeamBudgets()
    {
        var chainInfo = new ChaininfoSingleton
        {
            CurrentChainInfo = new GetBlockchainInfoResult { Moneysupply = 100_000_000 },
            BudgetWalletAmount = 0.1,
            FoundationWalletAmmount = 0.2
        };
        var controller = new GetMoneySupplyController(
            Options.Create(new ExplorerConfig { BudgetAddress = "budget", FoundationAddress = "foundation" }),
            chainInfo);

        var response = controller.Get()!;

        Assert.Equal(1, response.total_supply);
        Assert.Equal(0.7, response.circulating_supply, 8);
        Assert.Equal(0.1, response.team_budget);
        Assert.Equal(0.2, response.foundation_budget);
        Assert.Equal("budget", response.budget_address);
        Assert.Equal("foundation", response.foundation_address);
    }

    [Fact]
    public void GetUsesZeroSupplyWithoutNodeData()
    {
        var response = new GetMoneySupplyController(
            Options.Create(new ExplorerConfig()),
            new ChaininfoSingleton()).Get()!;

        Assert.Equal(0, response.total_supply);
        Assert.Equal(0, response.circulating_supply);
    }
}
