using MongoDB.Driver;
using RottenPotatoes.Data.Mongo;
using RottenPotatoes.Migrator.Interfaces;
using RottenPotatoes.Migrator.Mappings;

namespace RottenPotatoes.Migrator.Services;

/// <summary>
/// Engangsmigrering MySQL -> MongoDB (svarer til MigrateToMongo.ts).
/// Sletter aldrig data: hvis en af collections allerede har dokumenter, stopper migreringen
/// før der skrives noget.
/// </summary>
public class MongoMigrationService : IMongoMigrationService
{
    private const int BatchSize = 10_000;

    /// <summary>Counters er med, så en gammel id-tæller fra API'et aldrig kan uddele id'er, der allerede findes.</summary>
    private static readonly string[] CollectionNames =
    [
        MongoCollections.Users, MongoCollections.Movies, MongoCollections.Series,
        MongoCollections.Ratings, MongoCollections.UserActivities, MongoCollections.Counters,
    ];

    private readonly IMySqlDataReader _reader;
    private readonly IMongoDatabase _database;

    public MongoMigrationService(IMySqlDataReader reader, IMongoDatabase database)
    {
        _reader = reader;
        _database = database;
    }

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"MongoDB: migrerer til databasen '{_database.DatabaseNamespace.DatabaseName}' ...");

        await EnsureCollectionsAreEmptyAsync(cancellationToken);
        await CreateIndexesAsync(cancellationToken);

        await MigrateUsersAsync(cancellationToken);
        await MigrateMoviesAsync(cancellationToken);
        await MigrateSeriesAsync(cancellationToken);
        await MigrateRatingsAsync(cancellationToken);
        await MigrateUserActivitiesAsync(cancellationToken);
        await MongoRatingViews.CreateAsync(_database, cancellationToken);
    }

    /// <summary>
    /// Indexes oprettes før data (som constraints i Neo4j-migreringen).
    /// Unikke indexes = MySQL's UNIQUE-nøgler, så MongoDB håndhæver de samme regler, når API'et skriver:
    ///   UQ_Users_Username / UQ_Users_Email -> users.username / users.email, med samme kollation som
    ///     MySQL (store/små bogstaver og accenter ignoreres).
    ///   UQ_Ratings_User_Movie / UQ_Ratings_User_Series -> ratings { userId, target.type, target.id }.
    ///   UQ_Reviews_RatingId behøver intet index: reviewet er ét indlejret felt på ratingen.
    /// ratings { target.type, target.id } = IX_Ratings_MovieId / IX_Ratings_SeriesId: gennemsnittet
    /// af en titels ratings, top-film og sletning af en titels ratings skal ikke læse alle ratings.
    /// </summary>
    public async Task CreateIndexesAsync(CancellationToken cancellationToken = default)
    {
        var unique = new CreateIndexOptions { Unique = true, Collation = MongoCollations.CaseAndAccentInsensitive };

        var users = _database.GetCollection<UserDocument>(MongoCollections.Users);
        await users.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<UserDocument>(Builders<UserDocument>.IndexKeys.Ascending(u => u.Username), unique),
            new CreateIndexModel<UserDocument>(Builders<UserDocument>.IndexKeys.Ascending(u => u.Email), unique),
        ], cancellationToken);

        var ratings = _database.GetCollection<RatingDocument>(MongoCollections.Ratings);
        await ratings.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<RatingDocument>(
                Builders<RatingDocument>.IndexKeys
                    .Ascending(r => r.UserId)
                    .Ascending(r => r.Target.Type)
                    .Ascending(r => r.Target.Id),
                new CreateIndexOptions { Unique = true }),
            new CreateIndexModel<RatingDocument>(
                Builders<RatingDocument>.IndexKeys
                    .Ascending(r => r.Target.Type)
                    .Ascending(r => r.Target.Id)),
        ], cancellationToken);

        var activities = _database.GetCollection<UserActivityDocument>(MongoCollections.UserActivities);
        await activities.Indexes.CreateOneAsync(
            new CreateIndexModel<UserActivityDocument>(
                Builders<UserActivityDocument>.IndexKeys
                    .Ascending(a => a.ArchivedAt)
                    .Ascending(a => a.CreatedAt)),
            cancellationToken: cancellationToken);

        Console.WriteLine("  indexes: users.username (unik), users.email (unik), ratings { userId, target } (unik), ratings { target }, userActivities { archivedAt, createdAt }");
    }

    private async Task EnsureCollectionsAreEmptyAsync(CancellationToken cancellationToken)
    {
        var notEmpty = new List<string>();

        foreach (var name in CollectionNames)
        {
            var count = await _database.GetCollection<object>(name)
                .CountDocumentsAsync(FilterDefinition<object>.Empty, new CountOptions { Limit = 1 }, cancellationToken);

            if (count > 0)
            {
                notEmpty.Add(name);
            }
        }

        if (notEmpty.Count > 0)
        {
            throw new InvalidOperationException(
                $"MongoDB-collections indeholder allerede data: {string.Join(", ", notEmpty)}. " +
                "Migratoren sletter ikke eksisterende data, så intet er ændret. " +
                "Slet databasen manuelt, hvis du vil migrere igen (se README).");
        }
    }

    private async Task MigrateUsersAsync(CancellationToken cancellationToken)
    {
        var users = await _reader.GetUsersAsync(cancellationToken);
        var documents = users.Select(MongoMappings.ToDocument);

        await InsertInBatchesAsync(MongoCollections.Users, documents, cancellationToken);
    }

    private async Task MigrateMoviesAsync(CancellationToken cancellationToken)
    {
        var movies = await _reader.GetMoviesWithRelationsAsync(cancellationToken);
        var averages = await _reader.GetMovieAverageRatingsAsync(cancellationToken);

        // Gennemsnittet beregnes ud fra Ratings i stedet for at læse Movies.AverageRating, så
        // migreringen giver rigtige værdier, også hvis ændringsscript 05 (som udfylder kolonnen)
        // ikke er kørt. Film uden ratings får 0.
        var documents = movies.Select(m => MongoMappings.ToDocument(m, averages.GetValueOrDefault(m.Id)));

        await InsertInBatchesAsync(MongoCollections.Movies, documents, cancellationToken);
    }

    private async Task MigrateSeriesAsync(CancellationToken cancellationToken)
    {
        var series = await _reader.GetSeriesWithRelationsAsync(cancellationToken);
        var averages = await _reader.GetSeriesAverageRatingsAsync(cancellationToken);

        // Beregnes ud fra Ratings af samme grund som for film (Series.AverageRating kom med script 05).
        var documents = series.Select(s => MongoMappings.ToDocument(s, averages.GetValueOrDefault(s.Id)));

        await InsertInBatchesAsync(MongoCollections.Series, documents, cancellationToken);
    }

    private async Task MigrateRatingsAsync(CancellationToken cancellationToken)
    {
        var collection = _database.GetCollection<RatingDocument>(MongoCollections.Ratings);
        var total = 0;

        // Læs og skriv i bidder, så alle 500.000 ratings ikke skal ligge i hukommelsen samtidig.
        await foreach (var batch in _reader.GetRatingsWithReviewsInBatchesAsync(BatchSize, cancellationToken))
        {
            await collection.InsertManyAsync(batch.Select(MongoMappings.ToDocument), cancellationToken: cancellationToken);
            total += batch.Count;
            Console.WriteLine($"  ratings: {total} ...");
        }

        Console.WriteLine($"  ratings: {total} dokumenter");
    }

    private async Task MigrateUserActivitiesAsync(CancellationToken cancellationToken)
    {
        var active = await _reader.GetUserActivitiesAsync(cancellationToken);
        var archived = await _reader.GetArchivedUserActivitiesAsync(cancellationToken);

        var documents = active.Select(MongoMappings.ToDocument)
            .Concat(archived.Select(MongoMappings.ToDocument));

        await InsertInBatchesAsync(MongoCollections.UserActivities, documents, cancellationToken);
    }

    private async Task InsertInBatchesAsync<T>(string collectionName, IEnumerable<T> documents, CancellationToken cancellationToken)
    {
        var collection = _database.GetCollection<T>(collectionName);
        var total = 0;

        foreach (var batch in documents.Chunk(BatchSize))
        {
            await collection.InsertManyAsync(batch, cancellationToken: cancellationToken);
            total += batch.Length;
        }

        Console.WriteLine($"  {collectionName}: {total} dokumenter");
    }
}
