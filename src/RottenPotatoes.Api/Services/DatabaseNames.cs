namespace RottenPotatoes.Api.Services;

/// <summary>
/// Nøgler til keyed services: hver database registrerer sin egen implementering af fx
/// IMovieService under sin nøgle (Program.cs), og controllerne vælger med [FromKeyedServices].
/// Værdierne er også første del af routen: api/mysql/..., api/mongodb/..., api/neo4j/...
/// </summary>
public static class DatabaseNames
{
    public const string MySql = "mysql";
    public const string MongoDb = "mongodb";
    public const string Neo4j = "neo4j";
}
