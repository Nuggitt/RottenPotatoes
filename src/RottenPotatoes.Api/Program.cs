using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Neo4j.Driver;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;
using RottenPotatoes.Api.Services;
using RottenPotatoes.Api.Services.Ai;
using RottenPotatoes.Api.Services.Mongo;
using RottenPotatoes.Api.Services.MySql;
using RottenPotatoes.Api.Services.Neo4j;
using RottenPotatoes.Data.Context;
using RottenPotatoes.Data.Mongo;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRottenPotatoesData(builder.Configuration.GetConnectionString("RottenPotatoes"), "RottenPotatoes");
builder.Services.AddRottenPotatoesMongo(builder.Configuration.GetConnectionString("MongoDb"), builder.Configuration["MongoDb:DatabaseName"]);
var neo4j = builder.Configuration.GetSection("Neo4j");
builder.Services.AddSingleton<IDriver>(_ => GraphDatabase.Driver(
    neo4j["Uri"] ?? throw new InvalidOperationException("Angiv Neo4j:Uri."),
    AuthTokens.Basic(
        neo4j["Username"] ?? throw new InvalidOperationException("Angiv Neo4j:Username."),
        neo4j["Password"] ?? throw new InvalidOperationException("Angiv Neo4j:Password."))));

builder.Services.AddSingleton<Neo4jTransactions>();
builder.Services.AddSingleton<Neo4jTitleStore>();

// Samme kontrakt, én implementering pr. database. Controllerne vælger med [FromKeyedServices]
// (fx MongoMoviesController -> DatabaseNames.MongoDb -> MongoMovieService).
builder.Services.AddKeyedScoped<IMovieService, MySqlMovieService>(DatabaseNames.MySql);
builder.Services.AddKeyedScoped<IMovieService, MongoMovieService>(DatabaseNames.MongoDb);
builder.Services.AddKeyedScoped<IMovieService, Neo4jMovieService>(DatabaseNames.Neo4j);
builder.Services.AddKeyedScoped<ISeriesService, MySqlSeriesService>(DatabaseNames.MySql);
builder.Services.AddKeyedScoped<ISeriesService, MongoSeriesService>(DatabaseNames.MongoDb);
builder.Services.AddKeyedScoped<ISeriesService, Neo4jSeriesService>(DatabaseNames.Neo4j);
builder.Services.AddKeyedScoped<IRatingService, MySqlRatingService>(DatabaseNames.MySql);
builder.Services.AddKeyedScoped<IRatingService, MongoRatingService>(DatabaseNames.MongoDb);
builder.Services.AddKeyedScoped<IRatingService, Neo4jRatingService>(DatabaseNames.Neo4j);
builder.Services.AddKeyedScoped<IAuthService, MySqlAuthService>(DatabaseNames.MySql);
builder.Services.AddKeyedScoped<IAuthService, MongoAuthService>(DatabaseNames.MongoDb);
builder.Services.AddKeyedScoped<IAuthService, Neo4jAuthService>(DatabaseNames.Neo4j);
builder.Services.AddKeyedScoped<IMovieReviewSummaryService, MySqlMovieReviewSummaryService>(DatabaseNames.MySql);
builder.Services.AddKeyedScoped<IMovieReviewSummaryService, MongoMovieReviewSummaryService>(DatabaseNames.MongoDb);
builder.Services.AddKeyedScoped<IMovieReviewSummaryService, Neo4jMovieReviewSummaryService>(DatabaseNames.Neo4j);
builder.Services.AddScoped<ReviewSummaryGenerator>();

// AI-berigelse via Ollama (OLLAMA_* i .env). Uden URL eller med Enabled=false kaldes modellen aldrig.
builder.Services.Configure<OllamaSettings>(builder.Configuration.GetSection("Ollama"));
builder.Services.AddHttpClient<OllamaClient>((sp, client) =>
{
    var baseUrl = sp.GetRequiredService<IOptions<OllamaSettings>>().Value.BaseUrl.Trim();
    if (Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var uri))
    {
        client.BaseAddress = uri;
    }
    client.Timeout = TimeSpan.FromMinutes(3);
});
builder.Services.AddScoped<MongoIdGenerator>();
builder.Services.AddScoped<MongoUserActivityLog>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<MongoUserActivityArchiver>();
builder.Services.AddHostedService<Neo4jUserActivityArchiver>();
builder.Services.AddSingleton<JwtTokenService>();

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwt = jwtSection.Get<JwtSettings>() ?? new JwtSettings();
if (jwt.Key.Length < 32)
{
    throw new InvalidOperationException("Jwt:Key mangler eller er under 32 tegn. Sæt JWT_SECRET i .env (se .env.example).");
}
builder.Services.Configure<JwtSettings>(jwtSection);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = JwtRegisteredClaimNames.UniqueName,
            RoleClaimType = "role",
        };
    });

// Én policy pr. database: et token gælder kun for den database, brugeren loggede ind i
// ("db"-claimet, se JwtTokenService). Policyen sættes på hver databases controllere.
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(DatabaseNames.MySql, policy => policy.RequireClaim(JwtTokenService.DatabaseClaim, DatabaseNames.MySql));
    options.AddPolicy(DatabaseNames.MongoDb, policy => policy.RequireClaim(JwtTokenService.DatabaseClaim, DatabaseNames.MongoDb));
    options.AddPolicy(DatabaseNames.Neo4j, policy => policy.RequireClaim(JwtTokenService.DatabaseClaim, DatabaseNames.Neo4j));
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Indsæt JWT'en fra POST /api/{database}/auth/login (uden 'Bearer '). Tokenet virker kun på samme databases endpoints.",
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
});

var app = builder.Build();

// Swagger UI er også slået til i skyen: opgaven bruger Swagger/Postman i stedet for en frontend.
app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
