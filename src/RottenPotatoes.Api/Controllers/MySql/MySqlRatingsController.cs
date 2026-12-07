using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.MySql;

/// <summary>Ratings og reviews i MySQL. Al logik ligger i RatingsControllerBase.</summary>
/// <remarks>Endpoints, der kræver login, accepterer kun tokens fra MySQL-login (policy pr. database).</remarks>
[Route("api/mysql")]
[Authorize(Policy = DatabaseNames.MySql)]
public class MySqlRatingsController : RatingsControllerBase
{
    public MySqlRatingsController([FromKeyedServices(DatabaseNames.MySql)] IRatingService ratingService)
        : base(ratingService)
    {
    }
}
