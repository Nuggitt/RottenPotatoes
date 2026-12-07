using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using RottenPotatoes.Api.DTOs;

namespace RottenPotatoes.Api.Security;

/// <summary>
/// Laver den JWT, som login svarer med. Fælles for alle databaser, så tokens har samme form.
/// </summary>
public class JwtTokenService
{
    /// <summary>
    /// Den database, brugeren loggede ind i ("mysql" eller "mongodb"). Hver database har sine egne
    /// brugere, og samme id kan være to forskellige personer i MySQL og MongoDB. Policies i
    /// Program.cs afviser derfor et token på en anden databases endpoints (403).
    /// </summary>
    public const string DatabaseClaim = "db";

    private readonly JwtSettings _jwt;

    public JwtTokenService(IOptions<JwtSettings> jwt)
    {
        _jwt = jwt.Value;
    }

    /// <summary>
    /// Signeret JWT med brugerens id, navn, rolle og database. Rollen er en kopi fra databasen på
    /// login-tidspunktet; [Authorize(Roles = ...)] læser den fra "role"-claimet.
    /// </summary>
    public AuthResponse CreateAuthResponse(ulong userId, string username, string role, string database)
    {
        var expiresAt = DateTime.UtcNow.AddMinutes(_jwt.ExpiresMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, username),
            new Claim("role", role),
            new Claim(DatabaseClaim, database),
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Key));

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });

        return new AuthResponse
        {
            Token = token,
            ExpiresAt = expiresAt,
            Username = username,
            Role = role,
        };
    }
}
