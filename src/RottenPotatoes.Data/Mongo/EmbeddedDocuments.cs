using MongoDB.Bson.Serialization.Attributes;

namespace RottenPotatoes.Data.Mongo;

// Indlejrede dokumenter. [BsonNoId] sørger for, at feltet hedder "id" og ikke "_id".

/// <summary>{ id, name } – bruges til genres, awards, streamingServices og series.actors/directors.</summary>
[BsonNoId]
public class NamedReference
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

/// <summary>{ id, name, dateOfBirth, biography } – bruges til movies.actors og movies.directors.</summary>
[BsonNoId]
public class PersonReference
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTime? DateOfBirth { get; set; }

    public string? Biography { get; set; }
}

/// <summary>{ type, id } – hvad en rating handler om. type er "movie" eller "series".</summary>
[BsonNoId]
public class RatingTarget
{
    public const string Movie = "movie";
    public const string Series = "series";

    /// <summary><see cref="Movie"/> eller <see cref="Series"/>.</summary>
    public string Type { get; set; } = string.Empty;

    public int Id { get; set; }
}

/// <summary>{ id, content, createdAt } – review indlejret i sin rating.</summary>
[BsonNoId]
public class EmbeddedReview
{
    public int Id { get; set; }

    public string Content { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

/// <summary>{ summary, praise, criticism, reviewCount, model, generatedAt } – AI-resumé indlejret i filmen.</summary>
[BsonNoId]
public class EmbeddedReviewSummary
{
    public string Summary { get; set; } = string.Empty;

    public string Praise { get; set; } = string.Empty;

    public string Criticism { get; set; } = string.Empty;

    public int ReviewCount { get; set; }

    public string Model { get; set; } = string.Empty;

    public DateTime GeneratedAt { get; set; }
}
