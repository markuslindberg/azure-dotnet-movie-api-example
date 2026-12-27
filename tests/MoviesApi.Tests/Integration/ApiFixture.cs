using System.Security.Cryptography;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoviesApi.Database;

namespace MoviesApi.Tests.Integration;

public sealed class ApiFixture : IAsyncLifetime
{
    private const string Image = "mcr.microsoft.com/mssql/azure-sql-db-server@sha256:a3591ad6a6b0e47e768de141cd211c0bef2bf0b739cec0ff21b777894d6b411a";
    private readonly string password = "Sql!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
    private readonly IContainer sql;
    private string connectionString = null!;
    private WebApplicationFactory<Program> factory = null!;
    public HttpClient Client { get; private set; } = null!;

    public ApiFixture()
    {
        sql = new ContainerBuilder(Image)
            .WithEnvironment("ACCEPT_EULA", "Y")
            .WithEnvironment("MSSQL_SA_PASSWORD", password)
            .WithPortBinding(1433, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
                ["sh", "-c", """SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -d master -l 5 -t 5 -Q "SELECT 1" """],
                wait => wait.WithTimeout(TimeSpan.FromMinutes(2))))
            .Build();
    }

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await sql.StartAsync(ct);
        var settings = new SqlConnectionStringBuilder
        {
            DataSource = $"{sql.Hostname},{sql.GetMappedPublicPort(1433)}",
            InitialCatalog = "master",
            UserID = "sa",
            Password = password,
            TrustServerCertificate = true,
            ConnectTimeout = 5
        };
        await using (var master = new SqlConnection(settings.ConnectionString))
        {
            await master.OpenAsync(ct);
            await using var create = new SqlCommand("CREATE DATABASE MoviesTests", master);
            await create.ExecuteNonQueryAsync(ct);
        }

        settings.InitialCatalog = "MoviesTests";
        connectionString = settings.ConnectionString;
        await using var db = OpenContext();
        using var ready = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ready.CancelAfter(TimeSpan.FromMinutes(2));
        while (!await db.Database.CanConnectAsync(ready.Token))
            await Task.Delay(TimeSpan.FromSeconds(1), ready.Token);

        Assert.Equal(5, await db.Database.SqlQuery<int>(
            $"SELECT CAST(SERVERPROPERTY('EngineEdition') AS int) AS [Value]").SingleAsync(ct));
        Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync(ct));
        await db.Database.MigrateAsync(ct);
        await db.Database.MigrateAsync(ct);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
        Assert.False(db.Database.HasPendingModelChanges());
        factory = CreateFactory();
        Client = factory.CreateClient();
        await AssertEmptyAsync();
    }

    public WebApplicationFactory<Program> CreateFactory(bool local = false) => new TestHost(connectionString, local);

    public static void Identify(HttpClient client, string role)
    {
        var principal = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
        {
            auth_typ = "aad",
            claims = new[] { new { typ = "roles", val = role } }
        });
        client.DefaultRequestHeaders.Remove("X-MS-CLIENT-PRINCIPAL");
        client.DefaultRequestHeaders.Remove("X-MS-CLIENT-PRINCIPAL-ID");
        client.DefaultRequestHeaders.Add("X-MS-CLIENT-PRINCIPAL", Convert.ToBase64String(principal));
        client.DefaultRequestHeaders.Add("X-MS-CLIENT-PRINCIPAL-ID", Guid.NewGuid().ToString());
    }

    public MoviesDbContext OpenContext() =>
        new(new DbContextOptionsBuilder<MoviesDbContext>().UseSqlServer(connectionString).Options);

    public async Task AssertEmptyAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = OpenContext();
        Assert.False(await db.Movies.AnyAsync(ct));
        Assert.False(await db.CharacterCredits.AnyAsync(ct));
        Assert.False(await db.People.AnyAsync(ct));
        Assert.False(await db.Genres.AnyAsync(ct));
    }

    public async ValueTask ResetAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = OpenContext();
        await db.Movies.ExecuteDeleteAsync(ct);
        await db.People.ExecuteDeleteAsync(ct);
        await db.Genres.ExecuteDeleteAsync(ct);
        await AssertEmptyAsync();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (factory is not null)
                await factory.DisposeAsync();
        }
        finally
        {
            await sql.DisposeAsync();
        }
    }

    private sealed class TestHost(string connection, bool local) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseEnvironment(local ? "Development" : "Testing")
                .UseSetting("WEBSITE_SITE_NAME", local ? "" : "movies-test")
                .UseSetting("WEBSITE_AUTH_ENABLED", local ? "false" : "true")
                .UseSetting("ConnectionStrings:Movies", connection);
    }
}
