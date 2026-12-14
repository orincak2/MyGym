using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using MyGym.Api;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Persistence;
using MyGym.Infrastructure.Server;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.SocialAuth.local.json", optional: true, reloadOnChange: false)
    .AddEnvironmentVariables().AddCommandLine(args);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
var development = builder.Environment.IsDevelopment();
var dataDirectory = builder.Configuration["MyGym:DataDirectory"] ??
    Path.Combine(builder.Environment.ContentRootPath, ".build", "data");

builder.Services.AddSingleton<DemoClock>();
builder.Services.AddSingleton<DemoFaults>();
builder.Services.AddSingleton(services => new SqliteDatabase(Path.Combine(dataDirectory, "mygym-api.db"),
    seed: development ? DemoSeed.Create(services.GetRequiredService<DemoClock>()) : null));
builder.Services.AddSingleton<ServerAccounts>();
builder.Services.AddSingleton<SocialSignInStore>();
builder.Services.AddSingleton(builder.Configuration.GetSection("SocialAuth").Get<SocialAuthSettings>() ?? new());
builder.Services.AddSingleton(_ => new ProviderHttp(new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(10) }));
builder.Services.AddSingleton<BrowserSocialProvider>();
builder.Services.AddSingleton<AppleSocialProvider>();
builder.Services.AddSingleton<SocialSignInFlow>();
builder.Services.AddScoped<RequestAccess>();
builder.Services.AddScoped(services => services.GetRequiredService<ServerAccounts>()
    .ForAccess(services.GetRequiredService<RequestAccess>().Token));
builder.Services.AddAuthentication("Bearer").AddScheme<AuthenticationSchemeOptions, AccessAuthentication>("Bearer", null);
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("accounts", limiter =>
    {
        limiter.PermitLimit = 45;
        limiter.Window = TimeSpan.FromMinutes(1);
    });
});

var app = builder.Build();
await app.Services.GetRequiredService<SqliteDatabase>().InitializeAsync();

app.UseExceptionHandler(error => error.Run(context => ApiProblems.Result(
    new GymException(ErrorCode.Unavailable, "ServerUnavailable"), context.TraceIdentifier).ExecuteAsync(context)));
app.UseStaticFiles();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    try { await next(context); }
    catch (GymException error) when (!context.Response.HasStarted)
    {
        await ApiProblems.Result(error, context.TraceIdentifier).ExecuteAsync(context);
    }
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", apiVersion = "v1" }));
var api = app.MapGroup("/v1");
api.MapAccounts(development);
api.MapSocialSignIn();
api.MapAccountContext();
api.MapMemberships(development);
api.MapTraining();
api.Map("/{**path}", (HttpContext context) => ApiProblems.Result(
    new GymException(ErrorCode.NotConfigured, "ServerFeatureNotConfigured"), context.TraceIdentifier))
    .RequireAuthorization();

await app.RunAsync();
