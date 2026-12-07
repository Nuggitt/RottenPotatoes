using Microsoft.AspNetCore.Identity;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// Registrering, login og logout mod collectionen "users" i MongoDB. Samme opbygning som
/// MySqlAuthService og samme password-hash (PBKDF2), så migrerede brugere kan logge ind med
/// det password, de havde i MySQL.
/// </summary>
public class MongoAuthService : IAuthService
{
    private readonly IMongoCollection<UserDocument> _users;
    private readonly IMongoCollection<UserActivityDocument> _activities;
    private readonly MongoIdGenerator _idGenerator;
    private readonly JwtTokenService _tokens;
    private readonly PasswordHasher<UserDocument> _passwordHasher = new();

    public MongoAuthService(IMongoDatabase database, MongoIdGenerator idGenerator, JwtTokenService tokens)
    {
        _users = database.GetCollection<UserDocument>(MongoCollections.Users);
        _activities = database.GetCollection<UserActivityDocument>(MongoCollections.UserActivities);
        _idGenerator = idGenerator;
        _tokens = tokens;
    }

    /// <summary>
    /// Brugernavne og emails sammenlignes uden forskel på store/små bogstaver og accenter, som i
    /// MySQL. Samme kollation som de unikke indexes på users, så MongoDB kan bruge dem.
    /// </summary>
    private IQueryable<UserDocument> Users =>
        _users.AsQueryable(new AggregateOptions { Collation = MongoCollations.CaseAndAccentInsensitive });

    private static UserDto ToDto(UserDocument u) => new()
    {
        Id = (ulong)u.Id,
        Username = u.Username,
        Email = u.Email,
        Role = u.Role,
    };

    /// <summary>
    /// Opretter brugeren med rollen User (registrering giver aldrig Admin). Passwordet gemmes aldrig,
    /// kun et salted PBKDF2-hash. To samtidige registreringer med samme navn afgøres af de unikke
    /// indexes på users.username og users.email (duplicate key -> null).
    /// </summary>
    public async Task<UserDto?> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var taken = await Users
            .AnyAsync(u => u.Username == request.Username || u.Email == request.Email, cancellationToken);
        if (taken)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        var user = new UserDocument
        {
            Id = await _idGenerator.NextIdAsync(MongoCounter.Users, cancellationToken),
            Username = request.Username,
            Email = request.Email,
            Role = RoleNames.User,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        try
        {
            await _users.InsertOneAsync(user, cancellationToken: cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return null;
        }

        return ToDto(user);
    }

    /// <summary>
    /// Samme svar (null) for ukendt bruger og forkert password, så man ikke kan gætte brugernavne.
    /// Et vellykket login logges som "Login" i userActivities.
    /// </summary>
    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var user = await Users
            .Where(u => u.Username == request.Username)
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null || !PasswordMatches(user, request.Password))
        {
            return null;
        }

        await LogActivityAsync(user.Id, "Login", cancellationToken);

        return _tokens.CreateAuthResponse((ulong)user.Id, user.Username, user.Role, DatabaseNames.MongoDb);
    }

    /// <summary>Logger "Logout" i userActivities. Tokenet kan ikke trækkes tilbage; klienten smider det selv væk.</summary>
    public Task LogoutAsync(ulong userId, CancellationToken cancellationToken = default)
        => LogActivityAsync(checked((int)userId), "Logout", cancellationToken);

    public async Task<UserDto?> GetUserAsync(ulong userId, CancellationToken cancellationToken = default)
    {
        // Id'et kommer fra tokenet (ulong som i MySQL); i MongoDB er id'er int.
        var id = checked((int)userId);

        var user = await _users.AsQueryable()
            .Where(u => u.Id == id)
            .FirstOrDefaultAsync(cancellationToken);

        return user is null ? null : ToDto(user);
    }

    /// <summary>
    /// I MySQL indsætter API'et en række i UserActivity; her et dokument i userActivities
    /// (archivedAt er null, indtil aktiviteten arkiveres).
    /// </summary>
    private async Task LogActivityAsync(int userId, string activityType, CancellationToken cancellationToken)
    {
        var activity = new UserActivityDocument
        {
            Id = await _idGenerator.NextIdAsync(MongoCounter.UserActivities, cancellationToken),
            UserId = userId,
            ActivityType = activityType,
            CreatedAt = DateTime.UtcNow,
        };

        await _activities.InsertOneAsync(activity, cancellationToken: cancellationToken);
    }

    /// <summary>Testbrugerne fra Mandatory 1 har "!seed-login-disabled:..." i stedet for et hash; de kan aldrig logge ind.</summary>
    private bool PasswordMatches(UserDocument user, string password)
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
