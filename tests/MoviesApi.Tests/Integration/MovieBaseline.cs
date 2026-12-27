using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MoviesApi.Database;

namespace MoviesApi.Tests.Integration;

public sealed class MovieBaseline(ApiFixture api, ITestOutputHelper output) : IClassFixture<ApiFixture>
{
    private readonly Dictionary<string, List<(double Milliseconds, int Commands, long Trips)>> samples = [];
    private readonly SqlTrips trips = new();
    private int commands;

    [Fact(Explicit = true)]
    public async Task MeasureMovieWorkload()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = api.CreateFactory();
        await using var measured = host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<MoviesDbContext>(options => options.AddInterceptors(trips).LogTo(
                (id, _) => id == RelationalEventId.CommandExecuting,
                _ => Interlocked.Increment(ref commands)))));
        using var client = measured.CreateClient();
        var small = Movie(3);
        var large = Movie(50);
        for (var i = 0; i < 100; i++)
        {
            if (i % 25 == 0)
                ApiFixture.Identify(client, "Movies.Write");
            using var seed = await client.PostAsJsonAsync("/movies", small, ct);
            Assert.Equal(HttpStatusCode.Created, seed.StatusCode);
        }

        for (var i = 0; i < 110; i++)
        {
            // Six writes per iteration; model multiple callers without disabling rate limits.
            if (i % 5 == 0)
                ApiFixture.Identify(client, "Movies.Write");
            if (i == 10)
                samples.Clear();

            using var created = await Measure("POST 3", () => client.PostAsJsonAsync("/movies", small, ct));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var path = created.Headers.Location!.ToString();
            using var ensemble = await Measure("POST 50", () => client.PostAsJsonAsync("/movies", large, ct));
            Assert.Equal(HttpStatusCode.Created, ensemble.StatusCode);
            foreach (var route in new[] { path, path + "/characters", path + "/directors",
                "/movies?genre=Drama&pageSize=10", "/movies?genre=Drama&pageSize=100" })
            {
                var label = route.StartsWith(path, StringComparison.Ordinal) ? "detail" + route[path.Length..] : route;
                using var read = await Measure(label, () => client.GetAsync(route, ct));
                Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            }

            async Task<HttpResponseMessage> Write(HttpMethod method, HttpResponseMessage current, object? body)
            {
                using var request = new HttpRequestMessage(method, path);
                request.Headers.IfMatch.Add(current.Headers.ETag!);
                if (body != null)
                    request.Content = JsonContent.Create(body);
                return await client.SendAsync(request, ct);
            }

            using var replaced = await Measure("PUT 3->50", () => Write(HttpMethod.Put, created, large));
            Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
            var pair = await Measure("PUT race (pair)", () => Task.WhenAll(
                Write(HttpMethod.Put, replaced, small), Write(HttpMethod.Put, replaced, small)));
            using var winner = Assert.Single(pair, r => r.StatusCode == HttpStatusCode.OK);
            using var stale = Assert.Single(pair, r => r.StatusCode == HttpStatusCode.PreconditionFailed);
            using var deleted = await Measure("DELETE", () => Write(HttpMethod.Delete, winner, null));
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        output.WriteLine("Scenario | p50/p95/p99 ms | operations/s | EF commands | SQL round trips");
        foreach (var (name, runs) in samples)
        {
            Assert.Equal(100, runs.Count);
            var times = runs.Select(r => r.Milliseconds).Order().ToArray();
            Assert.True(runs.Min(r => r.Commands) > 0);
            Assert.All(runs, run => Assert.True(run.Trips >= run.Commands));
            output.WriteLine($"{name} | {times[49]:F2}/{times[94]:F2}/{times[98]:F2} | " +
                $"{1000 / times.Average():F1} | {runs.Min(r => r.Commands)}-{runs.Max(r => r.Commands)} | " +
                $"{runs.Min(r => r.Trips)}-{runs.Max(r => r.Trips)}");
        }
    }

    private async Task<T> Measure<T>(string name, Func<Task<T>> run)
    {
        var before = Volatile.Read(ref commands);
        var previousTrips = trips.Total;
        var start = Stopwatch.GetTimestamp();
        var result = await run();
        var elapsed = Stopwatch.GetElapsedTime(start);
        if (!samples.TryGetValue(name, out var runs))
            samples[name] = runs = [];
        runs.Add((elapsed.TotalMilliseconds, Volatile.Read(ref commands) - before, trips.Total - previousTrips));
        return result;
    }

    private sealed class SqlTrips : DbConnectionInterceptor
    {
        private long total;
        public long Total => Interlocked.Read(ref total);

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            var sql = (SqlConnection)connection;
            sql.StatisticsEnabled = true;
            sql.ResetStatistics();
            return Task.CompletedTask;
        }

        public override Task ConnectionClosedAsync(DbConnection connection, ConnectionEndEventData eventData)
        {
            var stats = ((SqlConnection)connection).RetrieveStatistics();
            Interlocked.Add(ref total, (long)stats["ServerRoundtrips"]!);
            return Task.CompletedTask;
        }
    }

    private static object Movie(int count) => new
    {
        title = "Ensemble", year = 2025, runtime = 104, rating = 8.2,
        genres = new[] { new { name = "Drama" } },
        directors = new[] { new { name = "Director" } },
        characters = Enumerable.Range(1, count).Select(i =>
            new { name = $"Character {i}", role = "Guest", actor = new { name = $"Actor {i}" } }).ToArray()
    };
}
