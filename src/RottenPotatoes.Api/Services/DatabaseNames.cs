namespace RottenPotatoes.Api.Services;

/// <summary>
/// Nøgler til keyed services: hver database registrerer sin egen implementering af fx
/// IMovieService under sin nøgle (Program.cs), og controllerne vælger med [FromKeyedServices].
/// Værdierne er også første del af routen: api/mysql/..., api/mongodb/...
/// </summary>
public static class DatabaseNames
{
    public const string MySql = "mysql";
    public const string MongoDb = "mongodb";
}
