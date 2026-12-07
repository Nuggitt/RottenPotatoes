using Neo4j.Driver;

namespace RottenPotatoes.Api.Services.Neo4j;

public sealed class Neo4jTransactions(IDriver driver, IConfiguration configuration)
{
    private readonly string _database = configuration["Neo4j:Database"] ?? "neo4j";

    internal Task<T> ReadAsync<T>(Func<IAsyncQueryRunner, Task<T>> work, CancellationToken cancellationToken) =>
        RunAsync(work, write: false, cancellationToken);

    internal Task<T> WriteAsync<T>(Func<IAsyncQueryRunner, Task<T>> work, CancellationToken cancellationToken) =>
        RunAsync(work, write: true, cancellationToken);

    private async Task<T> RunAsync<T>(Func<IAsyncQueryRunner, Task<T>> work, bool write, CancellationToken cancellationToken)
    {
        await using var session = driver.AsyncSession(options => options.WithDatabase(_database));
        Task<T> Run(IAsyncQueryRunner tx)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return work(tx);
        }
        return write ? await session.ExecuteWriteAsync(Run) : await session.ExecuteReadAsync(Run);
    }
}
