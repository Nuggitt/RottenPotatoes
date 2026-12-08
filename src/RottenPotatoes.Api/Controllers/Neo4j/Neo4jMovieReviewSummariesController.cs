using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Neo4j;

/// <summary>AI-resuméer af anmeldelser i Neo4j. Al logik ligger i MovieReviewSummariesControllerBase.</summary>
[Route("api/neo4j/movies")]
[Authorize(Policy = DatabaseNames.Neo4j)]
public class Neo4jMovieReviewSummariesController([FromKeyedServices(DatabaseNames.Neo4j)] IMovieReviewSummaryService summaries)
    : MovieReviewSummariesControllerBase(summaries)
{
}
