IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE TABLE [Genres] (
        [Id] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [NormalizedName] nvarchar(80) COLLATE Latin1_General_100_BIN2 NOT NULL,
        CONSTRAINT [PK_Genres] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE TABLE [Movies] (
        [Id] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Year] int NOT NULL,
        [Runtime] int NOT NULL,
        [Rating] float NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Movies] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Movies_Rating] CHECK ([Rating] BETWEEN 0 AND 10),
        CONSTRAINT [CK_Movies_Runtime] CHECK ([Runtime] BETWEEN 1 AND 1440),
        CONSTRAINT [CK_Movies_Year] CHECK ([Year] BETWEEN 1000 AND 9999)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE TABLE [People] (
        [Id] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        CONSTRAINT [PK_People] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE TABLE [MovieGenres] (
        [MovieId] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [GenreId] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Position] int NOT NULL,
        CONSTRAINT [PK_MovieGenres] PRIMARY KEY ([MovieId], [GenreId]),
        CONSTRAINT [FK_MovieGenres_Genres_GenreId] FOREIGN KEY ([GenreId]) REFERENCES [Genres] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MovieGenres_Movies_MovieId] FOREIGN KEY ([MovieId]) REFERENCES [Movies] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE TABLE [CharacterCredits] (
        [Id] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [MovieId] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [Role] nvarchar(100) NOT NULL,
        [ActorId] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Position] int NOT NULL,
        CONSTRAINT [PK_CharacterCredits] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CharacterCredits_Movies_MovieId] FOREIGN KEY ([MovieId]) REFERENCES [Movies] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CharacterCredits_People_ActorId] FOREIGN KEY ([ActorId]) REFERENCES [People] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE TABLE [MovieDirectors] (
        [MovieId] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [PersonId] varchar(26) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Position] int NOT NULL,
        CONSTRAINT [PK_MovieDirectors] PRIMARY KEY ([MovieId], [PersonId]),
        CONSTRAINT [FK_MovieDirectors_Movies_MovieId] FOREIGN KEY ([MovieId]) REFERENCES [Movies] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_MovieDirectors_People_PersonId] FOREIGN KEY ([PersonId]) REFERENCES [People] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE INDEX [IX_CharacterCredits_ActorId] ON [CharacterCredits] ([ActorId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE INDEX [IX_CharacterCredits_MovieId] ON [CharacterCredits] ([MovieId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Genres_NormalizedName] ON [Genres] ([NormalizedName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE INDEX [IX_MovieDirectors_PersonId] ON [MovieDirectors] ([PersonId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE INDEX [IX_MovieGenres_GenreId_MovieId] ON [MovieGenres] ([GenreId], [MovieId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    CREATE INDEX [IX_Movies_Year_Id] ON [Movies] ([Year], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225171550_InitialMovies'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261225171550_InitialMovies', N'10.0.16');
END;

COMMIT;
GO

