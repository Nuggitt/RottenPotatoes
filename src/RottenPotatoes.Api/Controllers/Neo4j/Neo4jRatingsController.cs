using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Neo4j;

[Route("api/neo4j")]
[Authorize(Policy = DatabaseNames.Neo4j)]
public class Neo4jRatingsController : RatingsControllerBase
{
    public Neo4jRatingsController([FromKeyedServices(DatabaseNames.Neo4j)] IRatingService ratingService)
        : base(ratingService)
    {
    }
}
