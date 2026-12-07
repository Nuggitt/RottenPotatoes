using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Neo4j;

[Route("api/neo4j/series")]
[Authorize(Policy = DatabaseNames.Neo4j)]
public class Neo4jSeriesController : SeriesControllerBase
{
    public Neo4jSeriesController([FromKeyedServices(DatabaseNames.Neo4j)] ISeriesService seriesService)
        : base(seriesService)
    {
    }
}
