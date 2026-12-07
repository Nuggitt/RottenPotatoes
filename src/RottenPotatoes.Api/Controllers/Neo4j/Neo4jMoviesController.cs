using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Neo4j;

[Route("api/neo4j/movies")]
[Authorize(Policy = DatabaseNames.Neo4j)]
public class Neo4jMoviesController : MoviesControllerBase
{
    public Neo4jMoviesController([FromKeyedServices(DatabaseNames.Neo4j)] IMovieService movieService)
        : base(movieService)
    {
    }
}
