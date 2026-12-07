using Microsoft.AspNetCore.Identity;
using Neo4j.Driver;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;
using RottenPotatoes.Data.Neo4j;

namespace RottenPotatoes.Api.Services.Neo4j;

public sealed class Neo4jAuthService(IDriver driver, IConfiguration configuration, JwtTokenService tokens) : IAuthService
{
    private readonly string _database = configuration["Neo4j:Database"] ?? "neo4j";
    private readonly PasswordHasher<string> _passwords = new();

    public async Task<UserDto?> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parameters = new
        {
            username = request.Username,
            usernameKey = Neo4jUserKeys.Normalize(request.Username),
            email = request.Email,
            emailKey = Neo4jUserKeys.Normalize(request.Email),
            role = RoleNames.User,
            passwordHash = _passwords.HashPassword(request.Username, request.Password),
        };
        await using var session = driver.AsyncSession(options => options.WithDatabase(_database));
        try
        {
            return await session.ExecuteWriteAsync(async tx =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var cursor = await tx.RunAsync("""
                    MATCH (sequence:IdSequence {name: 'User'})
                    SET sequence.value = sequence.value + 1
                    CREATE (user:User {id: sequence.value, username: $username, usernameKey: $usernameKey,
                                       email: $email, emailKey: $emailKey, role: $role, passwordHash: $passwordHash})
                    RETURN user.id AS id, user.username AS username, user.email AS email, user.role AS role
                    """, parameters);
                return ToDto(await cursor.SingleAsync());
            });
        }
        catch (ClientException ex) when (ex.Code == "Neo.ClientError.Schema.ConstraintValidationFailed")
        {
            // Username and email keys are unique, including under concurrent registrations.
            return null;
        }
    }

    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var usernameKey = Neo4jUserKeys.Normalize(request.Username);
        var user = await ReadOneAsync("""
            MATCH (user:User {usernameKey: $usernameKey})
            RETURN user.id AS id, user.username AS username, user.role AS role, user.passwordHash AS passwordHash
            """, new { usernameKey }, record => new LoginUser(
                record["id"].As<long>(), record["username"].As<string>(), record["role"].As<string>(),
                record["passwordHash"].As<string>()), cancellationToken);
        if (user is null || !PasswordMatches(user, request.Password))
        {
            return null;
        }

        await LogActivityAsync(user.Id, "Login", cancellationToken);
        return tokens.CreateAuthResponse(checked((ulong)user.Id), user.Username, user.Role, DatabaseNames.Neo4j);
    }

    public Task LogoutAsync(ulong userId, CancellationToken cancellationToken = default) =>
        LogActivityAsync(checked((long)userId), "Logout", cancellationToken);

    public Task<UserDto?> GetUserAsync(ulong userId, CancellationToken cancellationToken = default) =>
        ReadOneAsync("""
            MATCH (user:User {id: $id})
            RETURN user.id AS id, user.username AS username, user.email AS email, user.role AS role
            """, new { id = checked((long)userId) }, ToDto, cancellationToken);

    private async Task<T?> ReadOneAsync<T>(string query, object parameters, Func<IRecord, T> map,
        CancellationToken cancellationToken) where T : class
    {
        await using var session = driver.AsyncSession(options => options.WithDatabase(_database));
        return await session.ExecuteReadAsync(async tx =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cursor = await tx.RunAsync(query, parameters);
            return await cursor.FetchAsync() ? map(cursor.Current) : null;
        });
    }

    private async Task LogActivityAsync(long id, string activityType, CancellationToken cancellationToken)
    {
        await using var session = driver.AsyncSession(options => options.WithDatabase(_database));
        await session.ExecuteWriteAsync(async tx =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cursor = await tx.RunAsync("""
                MATCH (user:User {id: $id}), (sequence:IdSequence {name: 'UserActivity'})
                SET sequence.value = sequence.value + 1
                CREATE (user)-[:PERFORMED]->(activity:UserActivity {id: sequence.value, activityType: $activityType,
                                                                    createdAt: datetime({timezone: 'UTC'})})
                RETURN activity.id AS id
                """, new { id, activityType });
            await cursor.SingleAsync();
        });
    }

    private bool PasswordMatches(LoginUser user, string password)
    {
        try
        {
            return _passwords.VerifyHashedPassword(user.Username, user.PasswordHash, password)
                != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            // Seed users have a login-disabled marker instead of a PBKDF2 hash.
            return false;
        }
    }

    private static UserDto ToDto(IRecord record) => new()
    {
        Id = checked((ulong)record["id"].As<long>()),
        Username = record["username"].As<string>(),
        Email = record["email"].As<string>(),
        Role = record["role"].As<string>(),
    };

    private sealed record LoginUser(long Id, string Username, string Role, string PasswordHash);
}
