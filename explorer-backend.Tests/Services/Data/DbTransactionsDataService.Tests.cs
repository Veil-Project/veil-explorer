using System.Reflection;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services.Data;
using Xunit;

namespace ExplorerBackend.Tests.Services.Data;

public sealed class DbTransactionsDataServiceTests
{
    [Fact]
    public async Task RepositoryMethods_ForwardCallsAndConversionIsUnsupported()
    {
        var repository = DispatchProxy.Create<ITransactionsRepository, TransactionsRepositoryProxy>();
        var proxy = (TransactionsRepositoryProxy)(object)repository;
        var transaction = new Transaction { txid_hex = "tx-1" };
        var fullTransaction = new TransactionExtended { txid_hex = "tx-1" };
        var transactions = new List<TransactionExtended> { fullTransaction };
        proxy.Transaction = transaction;
        proxy.FullTransaction = fullTransaction;
        proxy.Transactions = transactions;
        proxy.ProbeResult = "hex";
        var service = new DbTransactionsDataService(repository);
        using var cancellation = new CancellationTokenSource();

        Assert.Same(transaction, await service.GetTransactionByIdAsync("tx-1", cancellation.Token));
        Assert.Same(fullTransaction, await service.GetTransactionFullByIdAsync("tx-1", cancellation.Token));
        Assert.Same(transactions, await service.GetTransactionsForBlockAsync(5, 1, 2, false, cancellation.Token));
        Assert.Equal("hex", await service.ProbeTransactionByHashAsync("tx-1", cancellation.Token));
        Assert.Equal(4, proxy.Calls);
        Assert.Equal(cancellation.Token, proxy.LastCancellationToken);
        Assert.Throws<NotSupportedException>(() =>
            service.ToTransactionExtended([new GetRawTransactionResult()], 5));
    }

    public class TransactionsRepositoryProxy : DispatchProxy
    {
        public Transaction? Transaction { get; set; }
        public TransactionExtended? FullTransaction { get; set; }
        public List<TransactionExtended>? Transactions { get; set; }
        public string? ProbeResult { get; set; }
        public int Calls { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            LastCancellationToken = (CancellationToken)args![^1]!;
            return targetMethod?.Name switch
            {
                nameof(ITransactionsRepository.GetTransactionByIdAsync) => Task.FromResult(Transaction),
                nameof(ITransactionsRepository.GetTransactionFullByIdAsync) => Task.FromResult(FullTransaction),
                nameof(ITransactionsRepository.GetTransactionsForBlockAsync) => Task.FromResult(Transactions),
                nameof(ITransactionsRepository.ProbeTransactionByHashAsync) => Task.FromResult(ProbeResult),
                _ => throw new NotSupportedException(targetMethod?.Name)
            };
        }
    }
}
