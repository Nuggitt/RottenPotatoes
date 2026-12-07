using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// En id-tæller i collectionen "counters" (svarer til AUTO_INCREMENT på en MySQL-tabel).
/// <paramref name="CollectionName"/> og <paramref name="IdField"/> fortæller, hvor de eksisterende
/// id'er ligger, så tælleren kan startes ved det højeste id fra migreringen.
/// </summary>
public sealed record MongoCounter(string Name, string CollectionName, string IdField)
{
    public static readonly MongoCounter Users = new("users", MongoCollections.Users, "_id");
    public static readonly MongoCounter Movies = new("movies", MongoCollections.Movies, "_id");
    public static readonly MongoCounter Series = new("series", MongoCollections.Series, "_id");
    public static readonly MongoCounter Ratings = new("ratings", MongoCollections.Ratings, "_id");
    public static readonly MongoCounter UserActivities = new("userActivities", MongoCollections.UserActivities, "_id");

    /// <summary>Reviews er indlejret i deres rating, så det højeste review-id findes i ratings.review.id.</summary>
    public static readonly MongoCounter Reviews = new("reviews", MongoCollections.Ratings, "review.id");
}
