using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Mongo;

/// <summary>Serier i MongoDB. Al logik ligger i SeriesControllerBase.</summary>
/// <remarks>Endpoints, der kræver login, accepterer kun tokens fra MongoDB-login (policy pr. database).</remarks>
[Route("api/mongodb/series")]
[Authorize(Policy = DatabaseNames.MongoDb)]
public class MongoSeriesController : SeriesControllerBase
{
    public MongoSeriesController([FromKeyedServices(DatabaseNames.MongoDb)] ISeriesService seriesService)
        : base(seriesService)
    {
    }
}
