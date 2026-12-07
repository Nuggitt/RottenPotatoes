using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.MySql;

/// <summary>Serier i MySQL. Al logik ligger i SeriesControllerBase.</summary>
/// <remarks>Endpoints, der kræver login, accepterer kun tokens fra MySQL-login (policy pr. database).</remarks>
[Route("api/mysql/series")]
[Authorize(Policy = DatabaseNames.MySql)]
public class MySqlSeriesController : SeriesControllerBase
{
    public MySqlSeriesController([FromKeyedServices(DatabaseNames.MySql)] ISeriesService seriesService)
        : base(seriesService)
    {
    }
}
