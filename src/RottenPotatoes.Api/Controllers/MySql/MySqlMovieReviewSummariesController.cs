using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.MySql;

/// <summary>AI-resuméer af anmeldelser i MySQL. Al logik ligger i MovieReviewSummariesControllerBase.</summary>
[Route("api/mysql/movies")]
[Authorize(Policy = DatabaseNames.MySql)]
public class MySqlMovieReviewSummariesController([FromKeyedServices(DatabaseNames.MySql)] IMovieReviewSummaryService summaries)
    : MovieReviewSummariesControllerBase(summaries)
{
}
