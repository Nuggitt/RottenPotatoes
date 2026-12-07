using MongoDB.Bson;
using MongoDB.Driver;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// Nye heltals-id'er til MongoDB-dokumenter. MongoDB har ingen AUTO_INCREMENT, og vores _id er
/// MySQL's id i stedet for et ObjectId, så referencerne fra migreringen (fx ratings.target.id)
/// bevares. Hver slags id har sin tæller i collectionen "counters" (<see cref="CounterDocument"/>).
/// $inc er atomisk, så to samtidige oprettelser aldrig får samme id. Tællerne er ikke med i
/// transaktioner: et id, der blev uddelt i en transaktion, som fejlede, bruges ikke igen
/// (som AUTO_INCREMENT i MySQL).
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
    /// Næste ledige id. Første gang efter migreringen findes tælleren ikke, så den startes ved det
    /// højeste eksisterende id. $max ændrer kun tælleren, hvis den nye værdi er større, så to
    /// samtidige første kald kan ikke sætte den tilbage.
    /// </summary>
    public async Task<int> NextIdAsync(MongoCounter counter, CancellationToken cancellationToken = default)
    {
        var id = await IncrementAsync(counter, cancellationToken);

        if (id is not null)
        {
            return id.Value;
        }

        var highestId = await GetHighestIdAsync(counter, cancellationToken);

        await _counters.UpdateOneAsync(
            c => c.Id == counter.Name,
            Builders<CounterDocument>.Update.Max(c => c.Value, highestId),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);

        return (await IncrementAsync(counter, cancellationToken))!.Value;
    }

    /// <summary>Tæller én op og returnerer den nye værdi, eller null, hvis tælleren ikke findes endnu.</summary>
    private async Task<int?> IncrementAsync(MongoCounter counter, CancellationToken cancellationToken)
    {
        var result = await _counters.FindOneAndUpdateAsync(
            c => c.Id == counter.Name,
            Builders<CounterDocument>.Update.Inc(c => c.Value, 1),
            new FindOneAndUpdateOptions<CounterDocument> { ReturnDocument = ReturnDocument.After },
            cancellationToken);

        return result?.Value;
    }

    /// <summary>
    /// Højeste id i feltet (0, hvis der ingen er). For _id bruges det automatiske index; for
    /// review.id gennemløbes ratings én gang, første gang et review oprettes.
    /// </summary>
    private async Task<int> GetHighestIdAsync(MongoCounter counter, CancellationToken cancellationToken)
    {
        var highest = await _database.GetCollection<BsonDocument>(counter.CollectionName)
            .Find(Builders<BsonDocument>.Filter.Exists(counter.IdField))
            .Sort(Builders<BsonDocument>.Sort.Descending(counter.IdField))
            .Project(Builders<BsonDocument>.Projection.Include(counter.IdField))
            .FirstOrDefaultAsync(cancellationToken);

        if (highest is null)
        {
            return 0;
        }

        // Følg stien, fx "review.id" -> highest["review"]["id"].
        BsonValue value = highest;
        foreach (var part in counter.IdField.Split('.'))
        {
            value = value[part];
        }

        return value.AsInt32;
    }
}
