using MongoDB.Driver;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// Svarer til MySQL-eventet ArchiveOldUserActivity: arkiverer aktivitet ældre end 90 dage.
/// Kører ved API-start (indhenter nedetid) og derefter hver dag kl. 01.00 UTC.
/// Dokumenterne bliver i userActivities; archivedAt skelner aktive fra arkiverede.
/// </summary>
public class MongoUserActivityArchiver : BackgroundService
{
    private readonly IMongoCollection<UserActivityDocument> _activities;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MongoUserActivityArchiver> _logger;

    public MongoUserActivityArchiver(IMongoDatabase database, TimeProvider timeProvider, ILogger<MongoUserActivityArchiver> logger)
    {
        _activities = database.GetCollection<UserActivityDocument>(MongoCollections.UserActivities);
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Samme tidspunkt bruges til både 90-dagesgrænsen og arkivdatoen.
            var now = _timeProvider.GetUtcNow().UtcDateTime;

            try
            {
                var cutoff = now.AddDays(-90);
                var result = await _activities.UpdateManyAsync(
                    a => a.ArchivedAt == null && a.CreatedAt < cutoff,
                    Builders<UserActivityDocument>.Update.Set(a => a.ArchivedAt, now),
                    cancellationToken: stoppingToken);

                // Hvert dokument opdateres atomisk. Filteret bevarer eksisterende arkivdatoer,
                // også ved genstart, parallelle API-instanser eller en delvist gennemført kørsel.
                _logger.LogInformation("MongoDB: arkiverede {Count} aktiviteter fra før {Cutoff} UTC.", result.ModifiedCount, cutoff);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "MongoDB: aktivitetsarkivering fejlede. Næste forsøg er ved næste daglige kørsel eller API-start.");
            }

            // Beregn fra tiden efter databasekaldet, så en langsom kørsel ikke forskyder kl. 01.
            var afterRun = _timeProvider.GetUtcNow();
            var nextRun = new DateTimeOffset(afterRun.UtcDateTime.Date.AddHours(1), TimeSpan.Zero);
            if (nextRun <= afterRun)
            {
                nextRun = nextRun.AddDays(1);
            }

            await Task.Delay(nextRun - afterRun, _timeProvider, stoppingToken);
        }
    }
}
