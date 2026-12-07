using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Mongo;

/// <summary>Film i MongoDB. Al logik ligger i MoviesControllerBase.</summary>
[Route("api/mongodb/movies")]
public class MongoMoviesController : MoviesControllerBase
{
    public MongoMoviesController([FromKeyedServices(DatabaseNames.MongoDb)] IMovieService movieService)
        : base(movieService)
    {
    }
}
