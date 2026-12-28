using System.Reflection;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services.Data;
using Xunit;

namespace ExplorerBackend.Tests.Services.Data;

public sealed class DbRawTransactionsDataServiceTests
{
    [Fact]
    public async Task Methods_ForwardTransactionsAndCancellationToRepository()
    {
        var repository = DispatchProxy.Create<IRawTxsRepository, RawTransactionsRepositoryProxy>();
        var proxy = (RawTransactionsRepositoryProxy)(object)repository;
        var transactionBytes = new byte[] { 0xaa, 0xbb };
        var transactions = new Dictionary<string, byte[]> { ["tx-1"] = transactionBytes };
        proxy.TransactionBytes = transactionBytes;
        proxy.Transactions = transactions;
        var service = new DbRawTransactionsDataService(repository);
        using var cancellation = new CancellationTokenSource();

        Assert.Same(transactionBytes, await service.GetTransactionByIdAsync("tx-1", cancellation.Token));
        Assert.Same(transactions, await service.GetTransactionsByIdsAsync(["tx-1"], cancellation.Token));
        Assert.Equal(2, proxy.Calls);
        Assert.Equal(cancellation.Token, proxy.LastCancellationToken);
    }

    public class RawTransactionsRepositoryProxy : DispatchProxy
    {
        public byte[]? TransactionBytes { get; set; }
        public Dictionary<string, byte[]>? Transactions { get; set; }
        public int Calls { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            LastCancellationToken = (CancellationToken)args![^1]!;
            return targetMethod?.Name switch
            {
                nameof(IRawTxsRepository.GetTransactionByIdAsync) => Task.FromResult(TransactionBytes),
                nameof(IRawTxsRepository.GetTransactionsByIdsAsync) => Task.FromResult(Transactions),
                _ => throw new NotSupportedException(targetMethod?.Name)
            };
        }
    }
}
