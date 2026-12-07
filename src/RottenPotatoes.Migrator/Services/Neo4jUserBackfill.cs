using Neo4j.Driver;
using RottenPotatoes.Migrator.Interfaces;
using RottenPotatoes.Migrator.Mappings;

namespace RottenPotatoes.Migrator.Services;

internal static class Neo4jUserBackfill
{
    internal static async Task<long> RunAsync(IDriver driver, string database, IMySqlDataReader reader)
    {
        await Neo4jSchema.EnsureAsync(driver, database);
        var users = await reader.GetUsersAsync();
        await using var session = driver.AsyncSession(options => options.WithDatabase(database));
        long updated = 0;
        foreach (var rows in users.Select(Neo4jMappings.ToRow).Chunk(5_000))
        {
            updated += await session.ExecuteWriteAsync(async tx =>
            {
                var cursor = await tx.RunAsync("""
                    UNWIND $rows AS row
                    MATCH (user:User {id: row.id})
                    WHERE user.passwordHash IS NULL AND user.username = row.username AND user.role = row.role
                    SET user.email = row.email, user.emailKey = row.emailKey,
                        user.usernameKey = row.usernameKey, user.passwordHash = row.passwordHash
                    RETURN count(user) AS updated
                    """, new { rows });
                return (await cursor.SingleAsync())["updated"].As<long>();
            });
        }
        return updated;
    }
}
