using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.MySql;

/// <summary>Serier i MySQL. Al logik ligger i SeriesControllerBase.</summary>
[Route("api/mysql/series")]
public class MySqlSeriesController : SeriesControllerBase
{
    public MySqlSeriesController([FromKeyedServices(DatabaseNames.MySql)] ISeriesService seriesService)
        : base(seriesService)
    {
    }
}
