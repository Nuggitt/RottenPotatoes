using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace RottenPotatoes.Data.Mongo;

/// <summary>Read-only resultat fra movieRatingOverview eller seriesRatingOverview.</summary>
public class RatingOverviewDocument
{
    /// <summary>Filmens eller seriens id fra den underliggende collection.</summary>
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    [BsonRepresentation(BsonType.Decimal128)]
    public decimal AverageRating { get; set; }

    public long NumberOfRatings { get; set; }
}
