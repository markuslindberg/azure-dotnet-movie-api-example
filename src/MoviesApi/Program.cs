using System.Text.Json.Serialization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Timeouts;
using MoviesApi;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using FastEndpoints;
using FastEndpoints.Swagger;
using MoviesApi.Database;
using MoviesApi.Services;
using NJsonSchema;
using NJsonSchema.Generation.TypeMappers;
using OpenTelemetry.Resources;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsProduction())
{
  builder.Services
    .AddOpenTelemetry()
    .UseAzureMonitor()
    .WithMetrics(metrics => metrics.AddMeter("MoviesApi.Commands"))
    .ConfigureResource(x => x.AddService(serviceName: "MoviesAPI"));
}

builder.Services
  .AddFastEndpoints()
  .SwaggerDocument(o =>
  {
    o.DocumentSettings = s =>
    {
      s.Title = "Movies API";
      s.Version = "v1";
      s.SchemaSettings.TypeMappers.Add(
        new PrimitiveTypeMapper(
          typeof(Ulid),
          schema =>
          {
            schema.Type = JsonObjectType.String;
            schema.Format = "ulid";
            schema.MinLength = 26;
            schema.MaxLength = 26;
          }));
    };
  });

const int maxBody = 2 * 1024 * 1024;
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxBody);
builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = maxBody);
builder.Services.AddAuthentication("EasyAuth")
    .AddScheme<AuthenticationSchemeOptions, EasyAuthHandler>("EasyAuth", _ => { });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Movies.Read", p => p.RequireRole("Movies.Read", "Movies.Write"));
    options.AddPolicy("Movies.Write", p => p.RequireRole("Movies.Write"));
    options.FallbackPolicy = options.DefaultPolicy;
});
builder.Services.AddRequestTimeouts(o => o.DefaultPolicy = new RequestTimeoutPolicy
{
    Timeout = TimeSpan.FromSeconds(30),
    WriteTimeoutResponse = context => Results.Problem(statusCode: 504).ExecuteAsync(context)
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, (string, bool)>(context =>
    {
        var caller = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.Connection.RemoteIpAddress?.ToString() ?? "local";
        var read = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
        return RateLimitPartition.GetFixedWindowLimiter((caller, read), key => new FixedWindowRateLimiterOptions
        {
            PermitLimit = key.Item2 ? 120 : 30,
            Window = TimeSpan.FromMinutes(1)
        });
    });
});
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddDbContext<MoviesDbContext>((services, options) =>
{
    var connection = services.GetRequiredService<IConfiguration>().GetConnectionString("Movies");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Configure ConnectionStrings:Movies.");
    var settings = new SqlConnectionStringBuilder(connection);
    if (string.IsNullOrWhiteSpace(settings.InitialCatalog) || string.IsNullOrWhiteSpace(settings.DataSource))
        throw new InvalidOperationException("Movies requires a SQL server and database name.");
    options.UseSqlServer(settings.ConnectionString, sql => sql.CommandTimeout(30));
});
builder.Services.AddScoped<IMovieQueries, MovieQueries>();
builder.Services.AddScoped<IMovieCommands, MovieCommands>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    _ = scope.ServiceProvider.GetRequiredService<MoviesDbContext>();

app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()!.Error;
    var (status, title) = error switch
    {
        MovieException expected => (expected.Status, expected.Message),
        BadHttpRequestException { StatusCode: 413 } => (413, "Request body too large."),
        DbUpdateConcurrencyException => (412, MovieException.Stale().Message),
        DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } =>
            (409, "Conflicting data. Reload before submitting again."),
        _ when (error as SqlException ?? error.InnerException as SqlException) is
            { IsTransient: true } or { Number: -2 or 10061 or 40613 } =>
            (503, "Database temporarily unavailable."),
        _ => (500, "An unexpected error occurred.")
    };
    await Results.Problem(statusCode: status, title: title).ExecuteAsync(context);
}));
app.UseStatusCodePages();
app.UseRouting();
app.UseRequestTimeouts();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    if (context.Request.ContentLength > maxBody)
        await Results.Problem(statusCode: 413).ExecuteAsync(context);
    else
        await next(context);
});
app.UseFastEndpoints(c =>
{
  c.Errors.UseProblemDetails();
  c.Errors.ContentType = "application/problem+json";
  c.Serializer.Options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
  c.Serializer.Options.Converters.Add(new Cysharp.Serialization.Json.UlidJsonConverter());
});
if (EasyAuthHandler.IsLocal(app.Environment, app.Configuration))
    app.UseSwaggerGen();

app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", async (MoviesDbContext db, CancellationToken ct) =>
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(5));
    try
    {
        await db.Movies.AnyAsync(timeout.Token);
        return Results.Ok();
    }
    catch (Exception ex) when (ex is SqlException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
    {
        app.Logger.LogWarning(ex, "Movies database readiness check failed");
        return Results.Problem(statusCode: 503, title: "Database not ready.");
    }
});

app.Run();

public partial class Program { }