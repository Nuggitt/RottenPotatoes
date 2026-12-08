using Neo4j.Driver;

namespace RottenPotatoes.Migrator.Services;

internal static class Neo4jSchema
{
    private static readonly (string Label, string Constraint)[] Sequences =
    [
        ("Movie", "movie_id_unique"),
        ("Series", "series_id_unique"),
        ("Rating", "rating_id_unique"),
        ("Review", "review_id_unique"),
        ("User", "user_id_unique"),
        ("UserActivity", "user_activity_id_unique"),
    ];

    internal static async Task EnsureAsync(IDriver driver, string database)
    {
        await using var session = driver.AsyncSession(options => options.WithDatabase(database));
        await (await session.RunAsync("""
            CREATE CONSTRAINT user_username_key_unique IF NOT EXISTS FOR (user:User) REQUIRE user.usernameKey IS UNIQUE
            """)).ConsumeAsync();
        await (await session.RunAsync("""
            CREATE CONSTRAINT user_email_key_unique IF NOT EXISTS FOR (user:User) REQUIRE user.emailKey IS UNIQUE
            """)).ConsumeAsync();
        await (await session.RunAsync("""
            CREATE CONSTRAINT id_sequence_name_unique IF NOT EXISTS FOR (sequence:IdSequence) REQUIRE sequence.name IS UNIQUE
            """)).ConsumeAsync();
        // Arkiveringsjobbet finder aktivitet ældre end 90 dage via createdAt.
        await (await session.RunAsync("""
            CREATE INDEX user_activity_created_at IF NOT EXISTS FOR (activity:UserActivity) ON (activity.createdAt)
            """)).ConsumeAsync();
        foreach (var (label, constraint) in Sequences)
        {
            await (await session.RunAsync($"CREATE CONSTRAINT {constraint} IF NOT EXISTS FOR (node:{label}) REQUIRE node.id IS UNIQUE"))
                .ConsumeAsync();
            await (await session.RunAsync($$"""
                MATCH (node:{{label}}) WHERE node.id IS NOT NULL
                WITH coalesce(max(node.id), 0) AS highestId
                MERGE (sequence:IdSequence {name: $name})
                ON CREATE SET sequence.value = 0
                SET sequence.value = CASE WHEN sequence.value < highestId THEN highestId ELSE sequence.value END
                """, new { name = label })).ConsumeAsync();
        }
    }
}
