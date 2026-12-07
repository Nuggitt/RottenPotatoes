using Neo4j.Driver;

namespace RottenPotatoes.Migrator.Services;

internal static class Neo4jMovieSchema
{
    internal static async Task EnsureAsync(IDriver driver, string database)
    {
        await using var session = driver.AsyncSession(options => options.WithDatabase(database));
        await (await session.RunAsync("""
            CREATE CONSTRAINT movie_id_unique IF NOT EXISTS FOR (movie:Movie) REQUIRE movie.id IS UNIQUE
            """)).ConsumeAsync();
        await (await session.RunAsync("""
            CREATE CONSTRAINT id_sequence_name_unique IF NOT EXISTS FOR (sequence:IdSequence) REQUIRE sequence.name IS UNIQUE
            """)).ConsumeAsync();
        await (await session.RunAsync("""
            MATCH (movie:Movie) WHERE movie.id IS NOT NULL
            WITH coalesce(max(movie.id), 0) AS highestId
            MERGE (sequence:IdSequence {name: 'Movie'})
            ON CREATE SET sequence.value = 0
            SET sequence.value = CASE WHEN sequence.value < highestId THEN highestId ELSE sequence.value END
            """)).ConsumeAsync();
    }
}
