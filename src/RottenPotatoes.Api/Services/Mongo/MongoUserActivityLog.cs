using MongoDB.Driver;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// Skriver brugeraktivitet i collectionen "userActivities". I MySQL gør triggers (Rating, Review,
/// RatingUpdated, RatingDeleted) og AuthService (Login, Logout) det samme i tabellen UserActivity.
/// MongoDB har ingen triggers, så servicen kaldes fra den kode, der ændrer data, i samme
/// transaktion som ændringen, så aktiviteten kun logges, hvis ændringen gemmes.
/// </summary>
public class MongoUserActivityLog
{
    private readonly IMongoCollection<UserActivityDocument> _activities;
    private readonly MongoIdGenerator _idGenerator;

    public MongoUserActivityLog(IMongoDatabase database, MongoIdGenerator idGenerator)
    {
        _activities = database.GetCollection<UserActivityDocument>(MongoCollections.UserActivities);
        _idGenerator = idGenerator;
    }

    /// <summary>Logger uden transaktion (login og logout ændrer ikke andre data).</summary>
    public async Task LogAsync(int userId, string activityType, CancellationToken cancellationToken = default)
        => await _activities.InsertOneAsync(await NewActivityAsync(userId, activityType, cancellationToken), cancellationToken: cancellationToken);

    /// <summary>Logger som en del af en transaktion, fx sammen med en ny rating.</summary>
    public async Task LogAsync(IClientSessionHandle transaction, int userId, string activityType, CancellationToken cancellationToken = default)
        => await _activities.InsertOneAsync(transaction, await NewActivityAsync(userId, activityType, cancellationToken), cancellationToken: cancellationToken);

    /// <summary>archivedAt er null, indtil aktiviteten arkiveres.</summary>
    private async Task<UserActivityDocument> NewActivityAsync(int userId, string activityType, CancellationToken cancellationToken) => new()
    {
        Id = await _idGenerator.NextIdAsync(MongoCounter.UserActivities, cancellationToken),
        UserId = userId,
        ActivityType = activityType,
        CreatedAt = DateTime.UtcNow,
    };
}
