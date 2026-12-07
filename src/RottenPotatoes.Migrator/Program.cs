using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MongoDB.Driver;
using Neo4j.Driver;
using RottenPotatoes.Data.Context;
using RottenPotatoes.Data.Mongo;
using RottenPotatoes.Migrator.Interfaces;
using RottenPotatoes.Migrator.Services;

// Engangsmigrering: MySQL -> MongoDB og Neo4j.
// Konfiguration: appsettings.json + miljøvariabler fra compose.yaml (passwords kommer fra .env).
var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});
var config = builder.Configuration;

// MySQL-brugeren rp_migrator har kun SELECT: migratoren kan ikke ændre data i MySQL.
builder.Services.AddRottenPotatoesData(config.GetConnectionString("RottenPotatoesMigrator"), "RottenPotatoesMigrator");

// Klienterne forbinder først, når de bruges. AddRottenPotatoesMongo slår også camelCase-feltnavne
// til (title, releaseDate ...) som i designet.
builder.Services.AddRottenPotatoesMongo(config.GetConnectionString("MongoDb"), config["MongoDb:DatabaseName"]);
builder.Services.AddSingleton<IDriver>(_ => GraphDatabase.Driver(
    Required(config, "Neo4j:Uri"),
    AuthTokens.Basic(Required(config, "Neo4j:Username"), Required(config, "Neo4j:Password"))));

builder.Services.AddScoped<IMySqlDataReader, MySqlDataReader>();
builder.Services.AddScoped<IMongoMigrationService, MongoMigrationService>();
builder.Services.AddScoped<INeo4jMigrationService, Neo4jMigrationService>();

// "mongo-views", "mongo-indexes" og "neo4j-schema" klargør databasen uden at genmigrere data.
// "mongo" og "neo4j" migrerer data; intet argument migrerer til begge.
var target = args.FirstOrDefault()?.ToLowerInvariant();
if (target is not (null or "mongo" or "neo4j" or "mongo-views" or "mongo-indexes" or "neo4j-schema"))
{
    Console.Error.WriteLine($"Ukendt mål '{target}'. Brug mongo, neo4j, mongo-views, mongo-indexes, neo4j-schema eller intet (begge).");
    return 1;
}

using var host = builder.Build();
using var scope = host.Services.CreateScope();

try
{
    if (target is "mongo-views")
    {
        await MongoRatingViews.CreateAsync(scope.ServiceProvider.GetRequiredService<IMongoDatabase>());
        Console.WriteLine("MongoDB: views oprettet/opdateret. Eksisterende data er bevaret.");
    }

    if (target is "mongo-indexes")
    {
        await scope.ServiceProvider.GetRequiredService<IMongoMigrationService>().CreateIndexesAsync();
        Console.WriteLine("MongoDB: indexes oprettet. Eksisterende data er bevaret.");
    }

    if (target is "neo4j-schema")
    {
        await Neo4jMovieSchema.EnsureAsync(scope.ServiceProvider.GetRequiredService<IDriver>(), config["Neo4j:Database"] ?? "neo4j");
        Console.WriteLine("Neo4j: film-id-sekvens og constraints klargjort. Eksisterende film er bevaret.");
    }

    if (target is null or "mongo")
    {
        await scope.ServiceProvider.GetRequiredService<IMongoMigrationService>().MigrateAsync();
        Console.WriteLine("MongoDB: migrering gennemført.");
    }

    if (target is null or "neo4j")
    {
        await scope.ServiceProvider.GetRequiredService<INeo4jMigrationService>().MigrateAsync();
        Console.WriteLine("Neo4j: migrering gennemført.");
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Migreringen fejlede: {ex.Message}");
    return 1;
}

return 0;

static string Required(IConfiguration config, string key)
{
    var value = config[key];
    return string.IsNullOrWhiteSpace(value)
        ? throw new InvalidOperationException($"Konfigurationen '{key}' mangler (miljøvariabel: {key.Replace(":", "__")}).")
        : value;
}
