using System.Text.Json;
using MoviesApi.Contracts.Data;
using MoviesApi.Contracts.Requests;
using MoviesApi.Validation;

namespace MoviesApi.Tests;

public sealed class MovieContractTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new Cysharp.Serialization.Json.UlidJsonConverter() }
    };

    [Fact]
    public void AListingCannotBeDeserializedAsAReplacement()
    {
        var summary = new MovieSummary(Ulid.NewUlid().ToString(), "Mirror", 2000, 120, 8.5);
        var listing = JsonSerializer.Serialize(summary, Json);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MovieInput>(listing, Json));
    }

    [Fact]
    public void ExplicitClearsAreValidButNullCollectionsAndNullCreditsAreNot()
    {
        var replacement = JsonSerializer.Deserialize<MovieInput>("""
            {"title":"Mirror","year":2000,"runtime":120,"rating":8.5,"genres":[],"directors":[],"characters":[]}
            """, Json)!;
        var validator = new UpdateMovieRequestValidator();
        var request = new UpdateMovieRequest(Ulid.NewUlid(), replacement, null);
        Assert.True(validator.Validate(request).IsValid);
        foreach (var invalid in new[]
                 {
                     replacement with { Characters = null! },
                     replacement with { Directors = null! },
                     replacement with { Genres = null! },
                     replacement with { Characters = [null!] }
                 })
            Assert.False(validator.Validate(request with { Movie = invalid }).IsValid);
    }
}
