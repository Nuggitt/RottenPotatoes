using MongoDB.Driver;

namespace RottenPotatoes.Api.Services.Mongo;

internal static class MongoCollations
{
    /// <summary>
    /// Sammenligner og sorterer tekst som MySQL-kollationen utf8mb4_0900_ai_ci: store/små bogstaver
    /// og accenter ignoreres (strength 1), så fx Language=english finder "English", og titler
    /// sorteres i samme rækkefølge som i MySQL. MongoDB sammenligner ellers tegn for tegn.
    /// </summary>
    public static readonly Collation CaseAndAccentInsensitive = new("en", strength: CollationStrength.Primary);
}
