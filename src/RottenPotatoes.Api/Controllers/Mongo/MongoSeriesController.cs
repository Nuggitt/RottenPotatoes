using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Mongo;

/// <summary>Serier i MongoDB. Al logik ligger i SeriesControllerBase.</summary>
[Route("api/mongodb/series")]
public class MongoSeriesController : SeriesControllerBase
{
    public MongoSeriesController([FromKeyedServices(DatabaseNames.MongoDb)] ISeriesService seriesService)
        : base(seriesService)
    {
    }
}
