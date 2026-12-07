using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.MySql;

/// <summary>Film i MySQL. Al logik ligger i MoviesControllerBase.</summary>
[Route("api/mysql/movies")]
public class MySqlMoviesController : MoviesControllerBase
{
    public MySqlMoviesController([FromKeyedServices(DatabaseNames.MySql)] IMovieService movieService)
        : base(movieService)
    {
    }
}
