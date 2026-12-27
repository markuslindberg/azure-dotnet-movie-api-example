using Microsoft.EntityFrameworkCore;
using MoviesApi.Domain;

namespace MoviesApi.Database;

public sealed class MoviesDbContext(DbContextOptions<MoviesDbContext> options) : DbContext(options)
{
    public DbSet<Movie> Movies => Set<Movie>();
    public DbSet<Person> People => Set<Person>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<CharacterCredit> CharacterCredits => Set<CharacterCredit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var movie = modelBuilder.Entity<Movie>();
        movie.Property(x => x.Title).HasMaxLength(200);
        movie.Property(x => x.Version).IsRowVersion();
        movie.HasIndex(x => new { x.Year, x.Id });
        movie.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Movies_Year", "[Year] BETWEEN 1000 AND 9999");
            t.HasCheckConstraint("CK_Movies_Runtime", "[Runtime] BETWEEN 1 AND 1440");
            t.HasCheckConstraint("CK_Movies_Rating", "[Rating] BETWEEN 0 AND 10");
        });

        var genre = modelBuilder.Entity<Genre>();
        genre.Property(x => x.Name).HasMaxLength(80);
        genre.Property(x => x.NormalizedName).HasMaxLength(80).UseCollation("Latin1_General_100_BIN2");
        genre.HasIndex(x => x.NormalizedName).IsUnique();
        modelBuilder.Entity<Person>().Property(x => x.Name).HasMaxLength(150);

        var genres = modelBuilder.Entity<MovieGenre>().ToTable("MovieGenres");
        genres.HasKey(x => new { x.MovieId, x.GenreId });
        genres.HasIndex(x => new { x.GenreId, x.MovieId });
        genres.HasOne(x => x.Genre).WithMany().HasForeignKey(x => x.GenreId).OnDelete(DeleteBehavior.Restrict);
        movie.HasMany(x => x.Genres).WithOne().HasForeignKey(x => x.MovieId);

        var directors = modelBuilder.Entity<MovieDirector>().ToTable("MovieDirectors");
        directors.HasKey(x => new { x.MovieId, x.PersonId });
        directors.HasOne(x => x.Person).WithMany().HasForeignKey(x => x.PersonId).OnDelete(DeleteBehavior.Restrict);
        movie.HasMany(x => x.Directors).WithOne().HasForeignKey(x => x.MovieId);

        var credit = modelBuilder.Entity<CharacterCredit>();
        credit.Property(x => x.Name).HasMaxLength(150);
        credit.Property(x => x.Role).HasMaxLength(100);
        credit.HasOne(x => x.Actor).WithMany().HasForeignKey("ActorId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        movie.HasMany(x => x.Characters).WithOne().HasForeignKey(x => x.MovieId);

        // Canonical ULID text sorts identically on every database, including cursor comparisons.
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties())
                     .Where(p => p.IsPrimaryKey() || p.IsForeignKey()))
        {
            property.SetMaxLength(26);
            property.SetIsUnicode(false);
            property.SetCollation("Latin1_General_100_BIN2");
        }
    }
}
