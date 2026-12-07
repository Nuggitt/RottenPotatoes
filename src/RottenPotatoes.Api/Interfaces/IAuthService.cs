using RottenPotatoes.Api.DTOs;

namespace RottenPotatoes.Api.Interfaces;

/// <summary>
/// Registrering, login (JWT) og logout. Fælles kontrakt for MySqlAuthService og MongoAuthService;
/// hver database har sine egne brugere.
/// </summary>
public interface IAuthService
{
    /// <summary>Opretter en bruger med rollen User. Null, hvis brugernavn eller email er i brug.</summary>
    Task<UserDto?> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>JWT ved korrekt brugernavn og password, ellers null. Logger "Login" som brugeraktivitet.</summary>
    Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>Logger "Logout" som brugeraktivitet. Selve tokenet smides væk af klienten.</summary>
    Task LogoutAsync(ulong userId, CancellationToken cancellationToken = default);

    Task<UserDto?> GetUserAsync(ulong userId, CancellationToken cancellationToken = default);
}
