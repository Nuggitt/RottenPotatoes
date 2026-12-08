using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Mongo;

/// <summary>AI-resuméer af anmeldelser i MongoDB. Al logik ligger i MovieReviewSummariesControllerBase.</summary>
[Route("api/mongodb/movies")]
[Authorize(Policy = DatabaseNames.MongoDb)]
public class MongoMovieReviewSummariesController([FromKeyedServices(DatabaseNames.MongoDb)] IMovieReviewSummaryService summaries)
    : MovieReviewSummariesControllerBase(summaries)
{
}
