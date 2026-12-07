using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Mongo;

/// <summary>Login i MongoDB. Al logik ligger i AuthControllerBase.</summary>
/// <remarks>Endpoints, der kræver login, accepterer kun tokens fra MongoDB-login (policy pr. database).</remarks>
[Route("api/mongodb/auth")]
[Authorize(Policy = DatabaseNames.MongoDb)]
public class MongoAuthController : AuthControllerBase
{
    public MongoAuthController([FromKeyedServices(DatabaseNames.MongoDb)] IAuthService authService)
        : base(authService)
    {
    }
}
