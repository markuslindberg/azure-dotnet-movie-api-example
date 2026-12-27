namespace MoviesApi.Domain;

public sealed class Movie
{
    public string Id { get; init; } = Ulid.NewUlid().ToString();
    public string Title { get; set; } = "";
    public int Year { get; set; }
    public int Runtime { get; set; }
    public double Rating { get; set; }
    public byte[] Version { get; private set; } = [];
    public List<MovieGenre> Genres { get; } = [];
    public List<MovieDirector> Directors { get; } = [];
    public List<CharacterCredit> Characters { get; } = [];
}

public sealed class Person
{
    public string Id { get; init; } = Ulid.NewUlid().ToString();
    public required string Name { get; init; }
}

public sealed class Genre
{
    public string Id { get; init; } = Ulid.NewUlid().ToString();
    public required string Name { get; init; }
    public required string NormalizedName { get; init; }

    public static string Normalize(string name) => name.Trim().ToUpperInvariant();
}

public sealed class MovieGenre
{
    public required string MovieId { get; init; }
    public required string GenreId { get; init; }
    public required Genre Genre { get; init; }
    public int Position { get; set; }
}

public sealed class MovieDirector
{
    public required string MovieId { get; init; }
    public required string PersonId { get; init; }
    public required Person Person { get; init; }
    public int Position { get; set; }
}

public sealed class CharacterCredit
{
    public string Id { get; init; } = Ulid.NewUlid().ToString();
    public required string MovieId { get; init; }
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public Person Actor { get; set; } = null!;
    public int Position { get; set; }
}
