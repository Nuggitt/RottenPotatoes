using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace RottenPotatoes.Data.Mongo;

public static class MongoServiceCollectionExtensions
{
    /// <summary>
    /// Registrerer <see cref="IMongoClient"/> og <see cref="IMongoDatabase"/> som singletons
    /// (driveren anbefaler én klient pr. program; den forbinder først, når den bruges) og
    /// slår camelCase-feltnavne til. Connection string sættes via miljøvariablen
    /// ConnectionStrings__MongoDb (compose.yaml + .env), databasenavnet via MongoDb__DatabaseName.
    /// </summary>
    public static IServiceCollection AddRottenPotatoesMongo(this IServiceCollection services, string? connectionString, string? databaseName)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:MongoDb' mangler. " +
                "Sæt miljøvariablen ConnectionStrings__MongoDb (se compose.yaml og .env).");
        }

        if (string.IsNullOrWhiteSpace(databaseName))
        {
            throw new InvalidOperationException(
                "Konfigurationen 'MongoDb:DatabaseName' mangler. Sæt miljøvariablen MongoDb__DatabaseName.");
        }

        MongoConventions.Register();

        services.AddSingleton<IMongoClient>(_ => new MongoClient(connectionString));
        services.AddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(databaseName));

        return services;
    }
}
