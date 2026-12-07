using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.MySql;

/// <summary>Film i MySQL. Al logik ligger i MoviesControllerBase.</summary>
/// <remarks>Endpoints, der kræver login, accepterer kun tokens fra MySQL-login (policy pr. database).</remarks>
[Route("api/mysql/movies")]
[Authorize(Policy = DatabaseNames.MySql)]
public class MySqlMoviesController : MoviesControllerBase
{
    public MySqlMoviesController([FromKeyedServices(DatabaseNames.MySql)] IMovieService movieService)
        : base(movieService)
    {
    }
}
