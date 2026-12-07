using Neo4j.Driver;

namespace RottenPotatoes.Api.Services.Neo4j;

internal static class Neo4jActivityLog
{
    internal static async Task AppendAsync(IAsyncQueryRunner tx, long userId, params string[] activityTypes)
    {
        var cursor = await tx.RunAsync("""
            MATCH (user:User {id: $userId}), (sequence:IdSequence {name: 'UserActivity'})
            SET sequence.value = sequence.value + size($activityTypes)
            WITH user, sequence.value - size($activityTypes) AS previousId, datetime({timezone: 'UTC'}) AS createdAt
            UNWIND range(0, size($activityTypes) - 1) AS offset
            CREATE (user)-[:PERFORMED]->(:UserActivity {id: previousId + offset + 1,
                activityType: $activityTypes[offset], createdAt: createdAt})
            RETURN count(*) AS created
            """, new { userId, activityTypes });
        if ((await cursor.SingleAsync())["created"].As<long>() != activityTypes.Length)
        {
            throw new InvalidOperationException("Neo4j-brugeren eller sekvensen til brugeraktivitet mangler.");
        }
    }
}
