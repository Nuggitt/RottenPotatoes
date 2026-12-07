using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.MySql;

/// <summary>Login i MySQL. Al logik ligger i AuthControllerBase.</summary>
/// <remarks>Endpoints, der kræver login, accepterer kun tokens fra MySQL-login (policy pr. database).</remarks>
[Route("api/mysql/auth")]
[Authorize(Policy = DatabaseNames.MySql)]
public class MySqlAuthController : AuthControllerBase
{
    public MySqlAuthController([FromKeyedServices(DatabaseNames.MySql)] IAuthService authService)
        : base(authService)
    {
    }
}
