using MongoDB.Bson;
using MongoDB.Driver;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// Nye heltals-id'er til MongoDB-dokumenter. MongoDB har ingen AUTO_INCREMENT, og vores _id er
/// MySQL's id i stedet for et ObjectId, så referencerne fra migreringen (fx ratings.target.id)
/// bevares. Hver collection har sin tæller i collectionen "counters" (<see cref="CounterDocument"/>).
/// $inc er atomisk, så to samtidige oprettelser aldrig får samme id.
/// </summary>
public class MongoIdGenerator
{
    private readonly IMongoDatabase _database;
    private readonly IMongoCollection<CounterDocument> _counters;

    public MongoIdGenerator(IMongoDatabase database)
    {
        _database = database;
        _counters = database.GetCollection<CounterDocument>(MongoCollections.Counters);
    }

    /// <summary>
    /// Næste ledige id i collectionen. Første gang efter migreringen findes tælleren ikke, så den
    /// startes ved det højeste _id i collectionen. $max ændrer kun tælleren, hvis den nye værdi er
    /// større, så to samtidige første kald kan ikke sætte den tilbage.
    /// </summary>
    public async Task<int> NextIdAsync(string collectionName, CancellationToken cancellationToken = default)
    {
        var id = await IncrementAsync(collectionName, cancellationToken);

        if (id is not null)
        {
            return id.Value;
        }

        var highestId = await GetHighestIdAsync(collectionName, cancellationToken);

        await _counters.UpdateOneAsync(
            c => c.Id == collectionName,
            Builders<CounterDocument>.Update.Max(c => c.Value, highestId),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);

        return (await IncrementAsync(collectionName, cancellationToken))!.Value;
    }

    /// <summary>Tæller én op og returnerer den nye værdi, eller null, hvis tælleren ikke findes endnu.</summary>
    private async Task<int?> IncrementAsync(string collectionName, CancellationToken cancellationToken)
    {
        var counter = await _counters.FindOneAndUpdateAsync(
            c => c.Id == collectionName,
            Builders<CounterDocument>.Update.Inc(c => c.Value, 1),
            new FindOneAndUpdateOptions<CounterDocument> { ReturnDocument = ReturnDocument.After },
            cancellationToken);

        return counter?.Value;
    }

    /// <summary>Højeste _id i collectionen (0, hvis den er tom). Bruger det automatiske index på _id.</summary>
    private async Task<int> GetHighestIdAsync(string collectionName, CancellationToken cancellationToken)
    {
        var highest = await _database.GetCollection<BsonDocument>(collectionName)
            .Find(FilterDefinition<BsonDocument>.Empty)
            .Sort(Builders<BsonDocument>.Sort.Descending("_id"))
            .Project(Builders<BsonDocument>.Projection.Include("_id"))
            .FirstOrDefaultAsync(cancellationToken);

        return highest?["_id"].AsInt32 ?? 0;
    }
}
