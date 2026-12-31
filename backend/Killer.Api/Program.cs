using Killer.Api.Contracts;
using Killer.Api.Data;
using Killer.Api.Models;
using Killer.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var databasePath = builder.Configuration["KILLER_DB_PATH"] ?? Path.Combine(AppContext.BaseDirectory, "killer.db");
if (databasePath != ":memory:")
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
builder.Services.AddDbContext<GameDbContext>(options => options.UseSqlite($"Data Source={databasePath};Default Timeout=30;"));
builder.Services.AddSingleton<OperationGate>();
builder.Services.AddSingleton<AdminAuth>();
builder.Services.AddScoped<GameService>();
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("admin-pin", limiter =>
    {
        limiter.PermitLimit = 6;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
        limiter.AutoReplenishment = true;
    });
});

var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com data:; img-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
    await next();
});
app.UseExceptionHandler();
app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
    await db.Database.EnsureCreatedAsync();
    if (!await db.Games.AnyAsync())
        db.Games.Add(new GameState());
    if (!await db.Players.AnyAsync())
    {
        var roster = new[] { "Maëlle", "Coline", "Dylan", "Marie", "Julien", "Charlène", "Quentin", "Rémy" };
        db.Players.AddRange(roster.Select((name, index) => new Player { Id = index + 1, Name = name }));
    }
    await db.SaveChangesAsync();
}

app.MapGet("/health", async (GameDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { status = "healthy" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

var api = app.MapGroup("/api");
api.MapGet("/game/status", async (GameService game, CancellationToken cancellationToken) =>
    Results.Ok(await game.GetStatusAsync(cancellationToken)));

api.MapPost("/game/start", async (GameService game, CancellationToken cancellationToken) =>
{
    var status = await game.StartNewGameAsync(cancellationToken: cancellationToken);
    return status is null ? Results.Conflict(new ApiMessage("Une partie est déjà en cours.")) : Results.Ok(status);
});

api.MapGet("/game/mission/{playerId:int}", async (int playerId, GameService game, HttpContext context, CancellationToken cancellationToken) =>
{
    context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
    context.Response.Headers.Pragma = "no-cache";
    context.Response.Headers.Expires = "0";
    var mission = await game.GetMissionAsync(playerId, cancellationToken);
    return mission is null ? Results.NotFound(new ApiMessage("Aucune mission disponible pour ce joueur.")) : Results.Ok(mission);
});

api.MapPost("/game/eliminations", async (EliminationRequest request, GameService game, CancellationToken cancellationToken) =>
{
    var result = await game.EliminateAsync(request.KillerPlayerId, request.EliminatedPlayerId, cancellationToken);
    if (!result.Success)
    {
        var status = result.Message.Contains("déjà éliminé", StringComparison.OrdinalIgnoreCase) || result.Message.Contains("partie en cours", StringComparison.OrdinalIgnoreCase)
            ? StatusCodes.Status409Conflict
            : StatusCodes.Status400BadRequest;
        return Results.Json(new ApiMessage(result.Message), statusCode: status);
    }
    return Results.Ok(result.Status);
});

api.MapPost("/admin/unlock", (AdminUnlockRequest request, AdminAuth auth, HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var result = auth.Unlock(request.Pin);
    return result.Valid
        ? Results.Ok(new AdminTokenResponse(result.Token!, result.ExpiresAtUtc))
        : Results.Json(new ApiMessage("Code PIN incorrect."), statusCode: StatusCodes.Status401Unauthorized);
}).RequireRateLimiting("admin-pin");

api.MapPost("/admin/start", async (GameService game, AdminAuth auth, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!IsAdmin(request, auth)) return Results.Unauthorized();
    return Results.Ok(await game.StartNewGameAsync(allowActiveRestart: true, cancellationToken: cancellationToken));
});

api.MapPost("/admin/undo", async (GameService game, AdminAuth auth, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!IsAdmin(request, auth)) return Results.Unauthorized();
    var result = await game.UndoLastEliminationAsync(cancellationToken);
    return result.Success ? Results.Ok(result.Status) : Results.Conflict(new ApiMessage(result.Message));
});

api.MapPost("/admin/reset", async (GameService game, AdminAuth auth, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!IsAdmin(request, auth)) return Results.Unauthorized();
    return Results.Ok(await game.ResetAsync(cancellationToken));
});

app.MapFallbackToFile("index.html");
app.Run();

static bool IsAdmin(HttpRequest request, AdminAuth auth)
{
    var header = request.Headers.Authorization.ToString();
    return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && auth.IsValid(header[7..]);
}

public partial class Program;
