#:project ../src/MoviesApi/MoviesApi.csproj
#:property PublishAot=false

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MoviesApi.Database;

// Offline comparison only. Never connect or replace the reviewed artifact.
using var db = new MoviesDbContext(new DbContextOptionsBuilder<MoviesDbContext>()
    .UseSqlServer("Server=localhost;Database=movies;Integrated Security=true")
    .Options);

if (!db.Database.GetMigrations().Any() || db.Database.HasPendingModelChanges())
    throw new InvalidOperationException("Missing migrations or stale model snapshot.");

var expected = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
var reviewed = File.ReadAllText("infra/migrations.sql");
if (expected.ReplaceLineEndings().TrimEnd() != reviewed.ReplaceLineEndings().TrimEnd())
    throw new InvalidOperationException("Regenerate and review infra/migrations.sql for this API revision.");
