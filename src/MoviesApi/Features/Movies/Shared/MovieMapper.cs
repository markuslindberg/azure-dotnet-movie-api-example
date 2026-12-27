using MoviesApi.Contracts.Data;
using MoviesApi.Domain;
using Riok.Mapperly.Abstractions;

namespace MoviesApi.Mappers;

[Mapper]
public static partial class MovieMapper
{
    public static partial NamedResponse ToResponse(Person person);
    [MapperIgnoreSource(nameof(Genre.NormalizedName))]
    public static partial NamedResponse ToResponse(Genre genre);

    public static MovieDetails ToDetails(Movie movie) => new(movie.Id, movie.Title, movie.Year, movie.Runtime, movie.Rating,
        movie.Genres.OrderBy(x => x.Position).Select(x => ToResponse(x.Genre)).ToList(),
        movie.Directors.OrderBy(x => x.Position).Select(x => ToResponse(x.Person)).ToList(),
        movie.Characters.OrderBy(x => x.Position)
            .Select(x => new CharacterResponse(x.Id, x.Name, x.Role, ToResponse(x.Actor))).ToList());
}