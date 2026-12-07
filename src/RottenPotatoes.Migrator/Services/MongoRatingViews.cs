using MongoDB.Bson;
using MongoDB.Driver;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Migrator.Services;

/// <summary>MongoDBs read-only modstykker til MySQLs to rating-views.</summary>
public static class MongoRatingViews
{
    public static async Task CreateAsync(IMongoDatabase database, CancellationToken cancellationToken = default)
    {
        await CreateViewAsync(database, MongoCollections.MovieRatingOverview, MongoCollections.Movies, RatingTarget.Movie, cancellationToken);
        await CreateViewAsync(database, MongoCollections.SeriesRatingOverview, MongoCollections.Series, RatingTarget.Series, cancellationToken);
        Console.WriteLine("  views: movieRatingOverview, seriesRatingOverview");
    }

    private static async Task CreateViewAsync(IMongoDatabase database, string name, string source, string targetType, CancellationToken cancellationToken)
    {
        // Start fra titlerne, så også titler uden ratings kommer med.
        // $lookup bruger ratings' target-index og returnerer kun ét sammendrag pr. titel,
        // ikke et array med alle rating-dokumenterne.
        BsonDocument[] pipeline =
        [
            BsonDocument.Parse($$"""
            {
                "$lookup": {
                    "from": "{{MongoCollections.Ratings}}",
                    "let": { "titleId": "$_id" },
                    "pipeline": [
                        { "$match": {
                            "target.type": "{{targetType}}",
                            "$expr": { "$eq": ["$target.id", "$$titleId"] }
                        } },
                        { "$group": {
                            "_id": null,
                            "averageRating": { "$avg": "$score" },
                            "numberOfRatings": { "$sum": 1 }
                        } }
                    ],
                    "as": "ratingSummary"
                }
            }
            """),
            // Scores er 0-10. +0.005 og afkortning til to decimaler giver samme
            // afrunding som MySQLs DECIMAL(4,2), også ved fx 8.125 -> 8.13.
            // MongoDBs $round ville i stedet afrunde halve til nærmeste lige tal.
            BsonDocument.Parse("""
            {
                "$project": {
                    "_id": 1,
                    "title": 1,
                    "averageRating": { "$trunc": [
                        { "$add": [
                            { "$ifNull": [{ "$first": "$ratingSummary.averageRating" }, { "$numberDecimal": "0" }] },
                            { "$numberDecimal": "0.005" }
                        ] },
                        2
                    ] },
                    "numberOfRatings": { "$ifNull": [{ "$first": "$ratingSummary.numberOfRatings" }, 0] }
                }
            }
            """),
        ];

        using var cursor = await database.ListCollectionsAsync(
            new ListCollectionsOptions { Filter = new BsonDocument("name", name) }, cancellationToken);
        var existing = await cursor.FirstOrDefaultAsync(cancellationToken);

        if (existing is null)
        {
            await database.CreateViewAsync<BsonDocument, BsonDocument>(name, source, pipeline, cancellationToken: cancellationToken);
        }
        else
        {
            if (existing["type"] != "view")
            {
                throw new InvalidOperationException($"'{name}' findes allerede og er ikke et view. Ingen data er slettet.");
            }

            // Opdatér definitionen ved genkørsel uden at droppe views eller data.
            await database.RunCommandAsync<BsonDocument>(new BsonDocument
            {
                { "collMod", name },
                { "viewOn", source },
                { "pipeline", new BsonArray(pipeline) },
            }, cancellationToken: cancellationToken);
        }
    }
}
