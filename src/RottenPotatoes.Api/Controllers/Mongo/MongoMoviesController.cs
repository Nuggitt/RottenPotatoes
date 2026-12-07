using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Mongo;

/// <summary>Film i MongoDB. Al logik ligger i MoviesControllerBase.</summary>
/// <remarks>Endpoints, der kræver login, accepterer kun tokens fra MongoDB-login (policy pr. database).</remarks>
[Route("api/mongodb/movies")]
[Authorize(Policy = DatabaseNames.MongoDb)]
public class MongoMoviesController : MoviesControllerBase
{
    public MongoMoviesController([FromKeyedServices(DatabaseNames.MongoDb)] IMovieService movieService)
        : base(movieService)
    {
    }
}
