using Neo4j.Driver;

namespace RottenPotatoes.Api.Services.Neo4j;

/// <summary>
/// Svarer til MySQL-eventet ArchiveOldUserActivity: arkiverer aktivitet ældre end 90 dage.
/// Kører ved API-start (indhenter nedetid) og derefter hver dag kl. 01.00 UTC.
/// Noderne bliver i grafen; archivedAt skelner aktive fra arkiverede.
/// </summary>
public class Neo4jUserActivityArchiver(Neo4jTransactions transactions, TimeProvider timeProvider,
    ILogger<Neo4jUserActivityArchiver> logger) : BackgroundService
{
    private const int BatchSize = 5_000;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Samme tidspunkt bruges til både 90-dagesgrænsen og arkivdatoen.
            var now = timeProvider.GetUtcNow();
            var cutoff = now.AddDays(-90);

            try
            {
                long archived = 0, batch;
                do
                {
                    // Én transaktion pr. batch holder heap-forbruget nede. Noden låses, før archivedAt
                    // tjekkes igen, så parallelle API-instanser ikke overskriver en eksisterende arkivdato.
                    batch = await transactions.WriteAsync(async tx =>
                    {
                        var cursor = await tx.RunAsync("""
                            MATCH (activity:UserActivity)
                            WHERE activity.createdAt < $cutoff AND activity.archivedAt IS NULL
                            WITH activity LIMIT $batchSize
                            SET activity._archiveLock = true REMOVE activity._archiveLock
                            WITH activity WHERE activity.archivedAt IS NULL
                            SET activity.archivedAt = $now
                            RETURN count(activity) AS archived
                            """, new { cutoff, now, batchSize = BatchSize });
                        return (await cursor.SingleAsync())["archived"].As<long>();
                    }, stoppingToken);
                    archived += batch;
                } while (batch > 0);

                logger.LogInformation("Neo4j: arkiverede {Count} aktiviteter fra før {Cutoff} UTC.", archived, cutoff.UtcDateTime);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Neo4j: aktivitetsarkivering fejlede. Næste forsøg er ved næste daglige kørsel eller API-start.");
            }

            // Beregn fra tiden efter databasekaldet, så en langsom kørsel ikke forskyder kl. 01.
            var afterRun = timeProvider.GetUtcNow();
            var nextRun = new DateTimeOffset(afterRun.UtcDateTime.Date.AddHours(1), TimeSpan.Zero);
            if (nextRun <= afterRun)
            {
                nextRun = nextRun.AddDays(1);
            }

            await Task.Delay(nextRun - afterRun, timeProvider, stoppingToken);
        }
    }
}
