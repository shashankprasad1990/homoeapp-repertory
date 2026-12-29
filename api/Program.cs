using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Npgsql;
using Repertory.Api;
#if !OFFLINE_BUILD
using Microsoft.AspNetCore.Authentication.JwtBearer;
#endif

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddSingleton(NpgsqlDataSource.Create(
    config.GetConnectionString("Repertory") ?? throw new InvalidOperationException("Missing connection string")));
builder.Services.AddSingleton<RepertoryStore>();
builder.Services.AddProblemDetails();
builder.Services.AddOutputCache(o => o.AddBasePolicy(p => p.Expire(TimeSpan.FromHours(1)).SetVaryByQuery("*")));

// Cloud Run appends the real client IP as the last X-Forwarded-For entry.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var perMinute = config.GetValue("RateLimit:PerMinute", 120);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));
});

var authority = config["Auth:Authority"];
var useAuth = !string.IsNullOrWhiteSpace(authority);
#if OFFLINE_BUILD
if (useAuth) throw new InvalidOperationException("This build has no JWT support.");
#else
builder.Services.AddOpenApi();
if (useAuth)
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
    {
        o.Authority = authority;
        o.Audience = config["Auth:Audience"];
    });
    builder.Services.AddAuthorization();
}
#endif

var app = builder.Build();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseRateLimiter();
if (useAuth) { app.UseAuthentication(); app.UseAuthorization(); }
app.UseOutputCache();
#if !OFFLINE_BUILD
app.MapOpenApi();
#endif
app.MapGet("/healthz", () => Results.Ok());

var api = app.MapGroup("/api/repertory");
if (useAuth) api.RequireAuthorization();
api.MapRepertory();
app.Run();
