using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace MoviesApi.Tests.Integration;

public sealed class EndpointsTest(ApiFixture api) : IClassFixture<ApiFixture>, IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private HttpClient Client => api.Client;

    // Tests in this class run serially against the one disposable database.
    public ValueTask InitializeAsync()
    {
        ApiFixture.Identify(Client, "Movies.Write");
        return ValueTask.CompletedTask;
    }
    public ValueTask DisposeAsync() => api.ResetAsync();

    private static JsonObject Movie(string title = "Mirror", string genre = "Drama", int year = 2000) =>
        new()
        {
            ["title"] = title, ["year"] = year, ["runtime"] = 120, ["rating"] = 8.5,
            ["genres"] = new JsonArray(new JsonObject { ["name"] = genre }),
            ["directors"] = new JsonArray(),
            ["characters"] = new JsonArray()
        };

    private static JsonObject Ensemble() => JsonNode.Parse("""
        {
          "title":"Mirror", "year":2000, "runtime":120, "rating":8.5,
          "genres":[{"name":"Drama"}],
          "directors":[{"name":"Alex","key":"director"}],
          "characters":[
            {"name":"West","role":"Lead","actor":{"ref":"director"}},
            {"name":"East","role":"Double","actor":{"ref":"director"}},
            {"name":"North","role":"Guest","actor":{"name":"Alex"}}
          ]
        }
        """)!.AsObject();

    private record Detail(JsonObject Body, string Tag)
    {
        public string Path => $"/movies/{Body["movieId"]}";
    }

    private static async Task<Detail> ReadDetail(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        var tag = response.Headers.ETag;
        Assert.NotNull(tag);
        Assert.False(tag.IsWeak);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.NotNull(body);
        Assert.True(Ulid.TryParse(body["movieId"]!.ToString(), out _));
        return new Detail(body, tag.Tag);
    }

    private async Task<Detail> Create(JsonObject movie)
    {
        using var response = await Client.PostAsJsonAsync("/movies", movie, Ct);
        var created = await ReadDetail(response, HttpStatusCode.Created);
        Assert.EndsWith(created.Path, response.Headers.Location?.ToString());
        await AssertPersisted(created);
        return created;
    }

    private async Task AssertPersisted(Detail expected, HttpClient? client = null)
    {
        using var response = await (client ?? Client).GetAsync(expected.Path, Ct);
        var actual = await ReadDetail(response, HttpStatusCode.OK);
        Assert.Equal(expected.Tag, actual.Tag);
        Assert.True(JsonNode.DeepEquals(expected.Body, actual.Body));
    }

    private async Task<HttpResponseMessage> Write(string path, string? tag, JsonNode? body = null)
    {
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Delete : HttpMethod.Put, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        if (tag is not null)
            request.Headers.TryAddWithoutValidation("If-Match", tag);
        return await Client.SendAsync(request, Ct);
    }

    private async Task<Detail> Replace(Detail current, JsonNode movie)
    {
        using var response = await Write(current.Path, current.Tag, movie);
        var result = await ReadDetail(response, HttpStatusCode.OK);
        Assert.Equal(current.Path, result.Path);
        Assert.NotEqual(current.Tag, result.Tag);
        await AssertPersisted(result);
        return result;
    }

    private static async Task Problem(HttpResponseMessage response, HttpStatusCode status)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var problem = await response.Content.ReadFromJsonAsync<JsonObject>(Ct);
            Assert.Equal((int)status, problem!["status"]!.GetValue<int>());
            Assert.False(string.IsNullOrWhiteSpace(problem["traceId"]?.ToString()));
        }
    }

    [Fact]
    public async Task SummaryAndMissingOrNullCollectionsCannotEraseRelationships()
    {
        var movie = await Create(Ensemble());
        var page = await Client.GetFromJsonAsync<JsonObject>("/movies", Ct);
        var summary = Assert.Single(page!["items"]!.AsArray())!.AsObject();
        Assert.Equal(movie.Body["movieId"]!.ToString(), summary["movieId"]!.ToString());
        await Problem(await Write(movie.Path, movie.Tag, summary), HttpStatusCode.BadRequest);

        foreach (var property in new[] { "characters", "directors", "genres" })
        {
            Assert.False(summary.ContainsKey(property));
            var partial = Movie("Do not save");
            partial.Remove(property);
            await Problem(await Write(movie.Path, movie.Tag, partial), HttpStatusCode.BadRequest);
            partial[property] = null;
            await Problem(await Write(movie.Path, movie.Tag, partial), HttpStatusCode.BadRequest);
        }
        await AssertPersisted(movie);

        var clear = Movie();
        clear["genres"] = new JsonArray();
        var cleared = await Replace(movie, clear);
        foreach (var property in new[] { "characters", "directors", "genres" })
            Assert.Empty(cleared.Body[property]!.AsArray());
        foreach (var route in new[] { "characters", "directors" })
            Assert.Empty((await Client.GetFromJsonAsync<JsonArray>($"{movie.Path}/{route}", Ct))!);
    }

    [Fact]
    public async Task InlinePeopleKeepIdentityAndCreditOrderAcrossMoviesEditsRestartsAndDelete()
    {
        var movie = await Create(Ensemble());
        var credits = movie.Body["characters"]!.AsArray();
        var director = movie.Body["directors"]![0]!["id"]!.ToString();
        Assert.Equal(3, credits.Count);
        Assert.Equal("West", credits[0]!["name"]!.ToString());
        Assert.Equal("East", credits[1]!["name"]!.ToString());
        Assert.Equal(director, credits[0]!["actor"]!["id"]!.ToString());
        Assert.Equal(director, credits[1]!["actor"]!["id"]!.ToString());
        Assert.NotEqual(director, credits[2]!["actor"]!["id"]!.ToString());
        foreach (var route in new[] { "characters", "directors" })
        {
            var rows = await Client.GetFromJsonAsync<JsonArray>($"{movie.Path}/{route}", Ct);
            Assert.True(JsonNode.DeepEquals(movie.Body[route], rows));
        }

        var shared = Movie("Sequel", " dRaMa ");
        shared["directors"] = new JsonArray(new JsonObject { ["id"] = director });
        var sequel = await Create(shared);
        Assert.True(JsonNode.DeepEquals(movie.Body["genres"], sequel.Body["genres"]));
        Assert.True(JsonNode.DeepEquals(movie.Body["directors"], sequel.Body["directors"]));

        var edit = Movie(genre: "Comedy");
        var credit = credits[1]!.DeepClone();
        credit["actor"] = new JsonObject { ["id"] = director };
        credit["role"] = "Lead";
        edit["characters"] = new JsonArray(credit);
        await Problem(await Write(sequel.Path, sequel.Tag, edit), HttpStatusCode.BadRequest);
        await AssertPersisted(sequel);
        var updated = await Replace(movie, edit);
        var retained = Assert.Single(updated.Body["characters"]!.AsArray())!;
        Assert.Equal(credit["id"]!.ToString(), retained["id"]!.ToString());
        Assert.Equal("Lead", retained["role"]!.ToString());
        Assert.Equal("Comedy", updated.Body["genres"]![0]!["name"]!.ToString());
        var drama = await Client.GetFromJsonAsync<JsonObject>("/movies?genre=Drama", Ct);
        Assert.Equal(sequel.Body["movieId"]!.ToString(), Assert.Single(drama!["items"]!.AsArray())!["movieId"]!.ToString());

        await using var restarted = api.CreateFactory();
        using var client = restarted.CreateClient();
        ApiFixture.Identify(client, "Movies.Read");
        await AssertPersisted(updated, client);
        await AssertPersisted(sequel, client);
        using var deleted = await Write(updated.Path, updated.Tag);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var comedy = await Client.GetFromJsonAsync<JsonObject>("/movies?genre=Comedy", Ct);
        Assert.Empty(comedy!["items"]!.AsArray());
        await AssertPersisted(sequel);
        foreach (var suffix in new[] { "", "/directors", "/characters" })
            await Problem(await Client.GetAsync(movie.Path + suffix, Ct), HttpStatusCode.NotFound);
        await Problem(await Write(movie.Path, updated.Tag, Movie()), HttpStatusCode.NotFound);
        await Problem(await Write(movie.Path, updated.Tag), HttpStatusCode.NotFound);
        await using var db = api.OpenContext();
        Assert.Equal(1, await db.Movies.CountAsync(Ct));
        Assert.Equal(2, await db.People.CountAsync(Ct));
        Assert.Equal(2, await db.Genres.CountAsync(Ct));
        Assert.False(await db.CharacterCredits.AnyAsync(Ct));
    }

    [Fact]
    public async Task OnlyLocalDevelopmentAllowsAnonymousMoviesAndSwagger()
    {
        await using var local = api.CreateFactory(local: true);
        using var client = local.CreateClient();
        using var page = await client.GetAsync("/movies", Ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        using var swagger = await client.GetAsync("/swagger/v1/swagger.json", Ct);
        Assert.Equal(HttpStatusCode.OK, swagger.StatusCode);
    }

    [Fact]
    public async Task HostedAccessRequiresAnEntraPrincipalAndTheCorrectRole()
    {
        await using var hosted = api.CreateFactory();
        using var client = hosted.CreateClient();
        await Problem(await client.GetAsync("/movies", Ct), HttpStatusCode.Unauthorized);
        ApiFixture.Identify(client, "Other");
        await Problem(await client.GetAsync("/movies", Ct), HttpStatusCode.Forbidden);
        ApiFixture.Identify(client, "Movies.Read");
        using var page = await client.GetAsync("/movies", Ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        await Problem(await client.PostAsJsonAsync("/movies", Movie(), Ct), HttpStatusCode.Forbidden);
        var path = $"/movies/{Ulid.NewUlid()}";
        await Problem(await client.PutAsJsonAsync(path, Movie(), Ct), HttpStatusCode.Forbidden);
        await Problem(await client.DeleteAsync(path, Ct), HttpStatusCode.Forbidden);
        using var swagger = await client.GetAsync("/swagger/index.html", Ct);
        Assert.Equal(HttpStatusCode.NotFound, swagger.StatusCode);
        await using var disabled = hosted.WithWebHostBuilder(builder => builder.UseSetting("WEBSITE_AUTH_ENABLED", "false"));
        using var untrusted = disabled.CreateClient();
        ApiFixture.Identify(untrusted, "Movies.Write");
        await Problem(await untrusted.GetAsync("/movies", Ct), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RequestLimitsSeparateReadersWritersAndCallers()
    {
        using var large = new ByteArrayContent(new byte[2 * 1024 * 1024 + 1]);
        await Problem(await Client.PostAsync("/movies", large, Ct), HttpStatusCode.RequestEntityTooLarge);
        for (var i = 1; i < 30; i++)
            await Problem(await Client.PostAsJsonAsync("/movies", Movie(title: ""), Ct), HttpStatusCode.BadRequest);
        await Problem(await Client.PostAsJsonAsync("/movies", Movie(), Ct), HttpStatusCode.TooManyRequests);
        for (var i = 0; i < 120; i++)
            await Problem(await Client.GetAsync("/movies?pageSize=0", Ct), HttpStatusCode.BadRequest);
        await Problem(await Client.GetAsync("/movies", Ct), HttpStatusCode.TooManyRequests);
        ApiFixture.Identify(Client, "Movies.Write");
        await Create(Movie());
    }

    [Fact]
    public async Task ExistingGenreAndNewGenreCanBeReorderedAndFilteredWithoutDuplicateMovies()
    {
        var movie = await Create(Movie());
        var existing = new JsonObject { ["id"] = movie.Body["genres"]![0]!["id"]!.ToString() };
        var edit = Movie(genre: "Comedy");
        edit["genres"]!.AsArray().Add(existing);
        var updated = await Replace(movie, edit);
        Assert.Equal("Drama", updated.Body["genres"]![1]!["name"]!.ToString());
        foreach (var filter in new[] { "", "?genre=Drama", "?genre=Comedy" })
        {
            var page = await Client.GetFromJsonAsync<JsonObject>("/movies" + filter, Ct);
            var item = Assert.Single(page!["items"]!.AsArray());
            Assert.Equal(movie.Body["movieId"]!.ToString(), item!["movieId"]!.ToString());
        }
        var duplicate = Movie(genre: " drama ");
        duplicate["genres"]!.AsArray().Add(existing.DeepClone());
        await Problem(await Write(updated.Path, updated.Tag, duplicate), HttpStatusCode.BadRequest);
        await AssertPersisted(updated);
    }

    [Fact]
    public async Task OmittedScalarsAndInvalidNestedFieldsCannotReplaceMovie()
    {
        var movie = await Create(Movie());
        foreach (var key in new[] { "title", "year", "runtime", "rating" })
        {
            var invalid = Ensemble();
            invalid.Remove(key);
            await Problem(await Write(movie.Path, movie.Tag, invalid), HttpStatusCode.BadRequest);
        }
        var edit = Ensemble();
        edit["characters"]![0]!["role"] = new string('x', 101);
        await Problem(await Write(movie.Path, movie.Tag, edit), HttpStatusCode.BadRequest);
        edit = Ensemble();
        edit["characters"]![0]!["actor"] = null;
        await Problem(await Write(movie.Path, movie.Tag, edit), HttpStatusCode.BadRequest);
        edit = Ensemble();
        edit["directors"]![0]!["name"] = new string('x', 151);
        await Problem(await Write(movie.Path, movie.Tag, edit), HttpStatusCode.BadRequest);
        edit = Ensemble();
        edit["genres"]![0]!["name"] = new string('x', 81);
        await Problem(await Write(movie.Path, movie.Tag, edit), HttpStatusCode.BadRequest);
        await AssertPersisted(movie);
    }

    [Fact]
    public async Task InvalidReferencesAndDuplicateLinksDoNotCreatePartialData()
    {
        var invalid = Ensemble();
        invalid["genres"]!.AsArray().Add(new JsonObject { ["name"] = " drama " });
        await Problem(await Client.PostAsJsonAsync("/movies", invalid, Ct), HttpStatusCode.BadRequest);
        invalid = Ensemble();
        invalid["directors"]!.AsArray().Add(new JsonObject { ["ref"] = "director" });
        await Problem(await Client.PostAsJsonAsync("/movies", invalid, Ct), HttpStatusCode.BadRequest);
        invalid = Ensemble();
        invalid["characters"]![2]!["actor"]!["key"] = "director";
        await Problem(await Client.PostAsJsonAsync("/movies", invalid, Ct), HttpStatusCode.BadRequest);
        invalid = Ensemble();
        invalid["characters"]![0]!["actor"]!["ref"] = "missing";
        await Problem(await Client.PostAsJsonAsync("/movies", invalid, Ct), HttpStatusCode.BadRequest);
        invalid = Ensemble();
        var unknown = Ulid.NewUlid().ToString();
        invalid["genres"]![0]!["id"] = unknown;
        await Problem(await Client.PostAsJsonAsync("/movies", invalid, Ct), HttpStatusCode.BadRequest);
        invalid["genres"]![0] = new JsonObject { ["id"] = unknown };
        await Problem(await Client.PostAsJsonAsync("/movies", invalid, Ct), HttpStatusCode.BadRequest);
        await api.AssertEmptyAsync();
    }

    [Fact]
    public async Task ConcurrentRelationshipChangesOnlyCommitOneVersionAndRejectStaleWrites()
    {
        var movie = await Create(Movie());
        foreach (var body in new JsonNode?[] { null, Movie() })
        {
            await Problem(await Write(movie.Path, null, body), HttpStatusCode.PreconditionRequired);
            foreach (var tag in new[] { "*", "invalid", $"W/{movie.Tag}", $"{movie.Tag}, {movie.Tag}" })
                await Problem(await Write(movie.Path, tag, body), HttpStatusCode.BadRequest);
        }

        var writes = await Task.WhenAll(
            Write(movie.Path, movie.Tag, Movie(genre: "Adventure")),
            Write(movie.Path, movie.Tag, Movie(genre: "Mystery")));
        using var success = Assert.Single(writes, r => r.IsSuccessStatusCode);
        await Problem(Assert.Single(writes, r => !r.IsSuccessStatusCode), HttpStatusCode.PreconditionFailed);
        var winner = await ReadDetail(success, HttpStatusCode.OK);
        Assert.NotEqual(movie.Tag, winner.Tag);
        Assert.Contains(winner.Body["genres"]![0]!["name"]!.ToString(), new[] { "Adventure", "Mystery" });
        await Problem(await Write(movie.Path, movie.Tag, Ensemble()), HttpStatusCode.PreconditionFailed);
        await Problem(await Write(movie.Path, movie.Tag), HttpStatusCode.PreconditionFailed);
        await AssertPersisted(winner);
        await using var db = api.OpenContext();
        Assert.Equal(2, await db.Genres.CountAsync(Ct));
        Assert.False(await db.People.AnyAsync(Ct));
    }

    [Fact]
    public async Task SqlFailureOnCreditInsertRollsBackMovieLinksAndInlineRecords()
    {
        var movie = await Create(Movie("Original", "Thriller"));
        await using var db = api.OpenContext();
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE CharacterCredits ADD CONSTRAINT CK_TestFailure CHECK (Name <> N'West')", Ct);
        try
        {
            await Problem(await Write(movie.Path, movie.Tag, Ensemble()), HttpStatusCode.InternalServerError);
            await AssertPersisted(movie);
            Assert.False(await db.People.AnyAsync(Ct));
            Assert.False(await db.CharacterCredits.AnyAsync(Ct));
            Assert.Equal(1, await db.Genres.CountAsync(Ct));
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE CharacterCredits DROP CONSTRAINT CK_TestFailure", Ct);
        }
    }

    [Fact]
    public async Task PageTiesUseIdOrderAndCursorIsBoundToInclusiveFilters()
    {
        var later = await Create(Movie("Later", year: 2001));
        var a = await Create(Movie("First"));
        var b = await Create(Movie("Second"));
        await Create(Movie("Other genre", "Comedy"));
        await Create(Movie("Earlier", year: 1999));
        await Create(Movie("Outside", year: 2002));
        const string query = "/movies?genre=Drama&yearMin=2000&yearMax=2001&pageSize=1";
        var first = await Client.GetFromJsonAsync<JsonObject>(query, Ct);
        var cursor = Uri.EscapeDataString(first!["nextCursor"]!.ToString());
        await Problem(await Client.GetAsync(query.Replace("Drama", "Comedy") + "&cursor=" + cursor, Ct),
            HttpStatusCode.BadRequest);
        await Problem(await Client.GetAsync(query.Replace("2001", "2002") + "&cursor=" + cursor, Ct),
            HttpStatusCode.BadRequest);
        var second = await Client.GetFromJsonAsync<JsonObject>(query + "&cursor=" + cursor, Ct);
        var next = Uri.EscapeDataString(second!["nextCursor"]!.ToString());
        var third = await Client.GetFromJsonAsync<JsonObject>(query + "&cursor=" + next, Ct);
        Assert.Null(third!["nextCursor"]);
        var actual = new[] { first, second, third }
            .Select(page => Assert.Single(page["items"]!.AsArray())!["movieId"]!.ToString());
        var expected = new[] { a, b }.Select(m => m.Body["movieId"]!.ToString())
            .Order(StringComparer.Ordinal).Append(later.Body["movieId"]!.ToString());
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task ScalarAndQueryBoundariesAreEnforced()
    {
        foreach (var query in new[] { "pageSize=0", "pageSize=101", "cursor=!", "yearMin=999",
                     "yearMax=10000", "yearMin=2001&yearMax=2000" })
            await Problem(await Client.GetAsync("/movies?" + query, Ct), HttpStatusCode.BadRequest);

        foreach (var (key, value) in new (string, JsonNode)[] {
                     ("title", " "), ("title", new string('x', 201)), ("year", 999), ("year", 10000),
                     ("runtime", 0), ("runtime", 1441), ("rating", -0.1), ("rating", 10.1) })
        {
            var invalid = Movie();
            invalid[key] = value;
            await Problem(await Client.PostAsJsonAsync("/movies", invalid, Ct), HttpStatusCode.BadRequest);
        }
        await api.AssertEmptyAsync();
        var min = Movie(year: 1000);
        min["runtime"] = 1;
        min["rating"] = 0;
        await Create(min);
        var max = Movie(new string('x', 200), year: 9999);
        max["runtime"] = 1440;
        max["rating"] = 10;
        await Create(max);
        var result = await Client.GetFromJsonAsync<JsonObject>("/movies?yearMin=1000&yearMax=9999&pageSize=100", Ct);
        Assert.Equal(2, result!["items"]!.AsArray().Count);
    }
}
