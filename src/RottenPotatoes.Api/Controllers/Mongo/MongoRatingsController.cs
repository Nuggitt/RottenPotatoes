using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Mongo;

/// <summary>Ratings og reviews i MongoDB. Al logik ligger i RatingsControllerBase.</summary>
/// <remarks>Endpoints, der kræver login, accepterer kun tokens fra MongoDB-login (policy pr. database).</remarks>
[Route("api/mongodb")]
[Authorize(Policy = DatabaseNames.MongoDb)]
public class MongoRatingsController : RatingsControllerBase
{
    public MongoRatingsController([FromKeyedServices(DatabaseNames.MongoDb)] IRatingService ratingService)
        : base(ratingService)
    {
    }
}
