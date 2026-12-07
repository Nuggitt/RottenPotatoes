namespace RottenPotatoes.Data.Mongo;

/// <summary>Navnene på collections i MongoDB-databasen (database/mongodb/design/).</summary>
public static class MongoCollections
{
    public const string Users = "users";
    public const string Movies = "movies";
    public const string Series = "series";
    public const string Ratings = "ratings";
    public const string UserActivities = "userActivities";

    /// <summary>Tællere til nye heltals-id'er (MongoDB har ingen AUTO_INCREMENT). Se <see cref="CounterDocument"/>.</summary>
    public const string Counters = "counters";

    public const string MovieRatingOverview = "movieRatingOverview";
    public const string SeriesRatingOverview = "seriesRatingOverview";
}
