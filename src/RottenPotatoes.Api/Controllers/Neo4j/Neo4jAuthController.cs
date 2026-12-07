using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers.Neo4j;

[Route("api/neo4j/auth")]
[Authorize(Policy = DatabaseNames.Neo4j)]
public class Neo4jAuthController : AuthControllerBase
{
    public Neo4jAuthController([FromKeyedServices(DatabaseNames.Neo4j)] IAuthService authService)
        : base(authService)
    {
    }
}
