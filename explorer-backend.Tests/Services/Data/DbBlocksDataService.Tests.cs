using System.Reflection;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services.Data;
using Xunit;

namespace ExplorerBackend.Tests.Services.Data;

public sealed class DbBlocksDataServiceTests
{
    [Fact]
    public async Task Methods_ForwardArgumentsToBlocksRepository()
    {
        var repository = DispatchProxy.Create<IBlocksRepository, BlocksRepositoryProxy>();
        var proxy = (BlocksRepositoryProxy)(object)repository;
        var expectedBlock = new Block { height = 7 };
        var expectedBlocks = new List<SimplifiedBlock> { new() { Height = 7 } };
        proxy.Block = expectedBlock;
        proxy.SimplifiedBlocks = expectedBlocks;
        proxy.ProbeHash = "hash-7";
        proxy.ProbeHeight = 7;
        var service = new DbBlocksDataService(repository);
        using var cancellation = new CancellationTokenSource();

        Assert.Same(expectedBlock, await service.GetBlockAsync("hash-7", 1, cancellation.Token));
        Assert.Same(expectedBlock, await service.GetBlockAsync(7, 1, cancellation.Token));
        Assert.Same(expectedBlock, await service.GetLatestBlockAsync(true, cancellation.Token));
        Assert.Same(expectedBlocks, await service.GetSimplifiedBlocksAsync(2, 3, SortDirection.ASC, cancellation.Token));
        Assert.Equal(7, await service.ProbeBlockByHashAsync("hash-7", cancellation.Token));
        Assert.Equal("hash-7", await service.ProbeHashByHeightAsync(7, cancellation.Token));
        Assert.Equal(6, proxy.Calls);
        Assert.Equal(cancellation.Token, proxy.LastCancellationToken);
    }

    public class BlocksRepositoryProxy : DispatchProxy
    {
        public Block? Block { get; set; }
        public List<SimplifiedBlock>? SimplifiedBlocks { get; set; }
        public string? ProbeHash { get; set; }
        public int? ProbeHeight { get; set; }
        public int Calls { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            LastCancellationToken = (CancellationToken)args![^1]!;
            return targetMethod?.Name switch
            {
                nameof(IBlocksRepository.GetBlockAsync) => Task.FromResult(Block),
                nameof(IBlocksRepository.GetLatestBlockAsync) => Task.FromResult(Block),
                nameof(IBlocksRepository.GetSimplifiedBlocksAsync) => Task.FromResult(SimplifiedBlocks!),
                nameof(IBlocksRepository.ProbeBlockByHashAsync) => Task.FromResult(ProbeHeight),
                nameof(IBlocksRepository.ProbeHashByHeightAsync) => Task.FromResult(ProbeHash),
                _ => throw new NotSupportedException(targetMethod?.Name)
            };
        }
    }
}
