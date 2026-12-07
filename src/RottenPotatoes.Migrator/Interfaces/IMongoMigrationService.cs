namespace RottenPotatoes.Migrator.Interfaces;

/// <summary>Engangsmigrering MySQL -> MongoDB (svarer til MigrateToMongo.ts).</summary>
public interface IMongoMigrationService
{
    Task MigrateAsync(CancellationToken cancellationToken = default);

    /// <summary>Opretter indexes uden at migrere eller slette dokumenter.</summary>
    Task CreateIndexesAsync(CancellationToken cancellationToken = default);
}
