using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;
using RottenPotatoes.Data.Context;
using RottenPotatoes.Data.Entities;

namespace RottenPotatoes.Api.Services.MySql;

/// <summary>Registrering, login og logout mod tabellen Users i MySQL.</summary>
public class MySqlAuthService : IAuthService
{
    private readonly RottenPotatoesDbContext _context;
    private readonly JwtTokenService _tokens;
    private readonly PasswordHasher<User> _passwordHasher = new();

    public MySqlAuthService(RottenPotatoesDbContext context, JwtTokenService tokens)
    {
        _context = context;
        _tokens = tokens;
    }

    /// <summary>
    /// Opretter brugeren med rollen User (registrering giver aldrig Admin). Passwordet gemmes aldrig,
    /// kun et salted PBKDF2-hash. To samtidige registreringer med samme navn afgøres af de unikke
    /// nøgler i Users (DbUpdateException -> null).
    /// </summary>
    public async Task<UserDto?> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var taken = await _context.Users
            .AnyAsync(u => u.Username == request.Username || u.Email == request.Email, cancellationToken);
        if (taken)
        {
            return null;
        }

        var user = new User
        {
            Username = request.Username,
            Email = request.Email,
            RoleId = RoleNames.UserRoleId,
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        _context.Users.Add(user);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return null;
        }

        return await GetUserAsync(user.Id, cancellationToken);
    }

    /// <summary>
    /// Samme svar (null) for ukendt bruger og forkert password, så man ikke kan gætte brugernavne.
    /// Et vellykket login logges som "Login" i UserActivity.
    /// </summary>
    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _context.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Username == request.Username, cancellationToken);

        if (user is null || !PasswordMatches(user, request.Password))
        {
            return null;
        }

        _context.UserActivities.Add(new UserActivity { UserId = user.Id, ActivityType = "Login" });
        await _context.SaveChangesAsync(cancellationToken);

        return _tokens.CreateAuthResponse(user.Id, user.Username, user.Role.Name, DatabaseNames.MySql);
    }

    /// <summary>Logger "Logout" i UserActivity. Tokenet kan ikke trækkes tilbage; klienten smider det selv væk.</summary>
    public async Task LogoutAsync(ulong userId, CancellationToken cancellationToken = default)
    {
        _context.UserActivities.Add(new UserActivity { UserId = userId, ActivityType = "Logout" });
        await _context.SaveChangesAsync(cancellationToken);
    }

    public Task<UserDto?> GetUserAsync(ulong userId, CancellationToken cancellationToken = default)
        => _context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserDto { Id = u.Id, Username = u.Username, Email = u.Email, Role = u.Role.Name })
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Testbrugerne fra Mandatory 1 har "!seed-login-disabled:..." i stedet for et hash; de kan aldrig logge ind.</summary>
    private bool PasswordMatches(User user, string password)
    {
        try
        {
            return _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password)
                != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
