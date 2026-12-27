namespace MoviesApi.Services;

public sealed class MovieException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
    public static MovieException Invalid(string message) => new(400, message);
    public static MovieException Missing() => new(404, "Movie not found.");
    public static MovieException Stale() => new(412, "The movie has changed. Retrieve its current ETag.");

    public static byte[] RequireVersion(string? header)
    {
        if (header == null)
            throw new MovieException(428, "If-Match is required.");
        var bytes = new byte[8];
        if (header.Length != 14 || header[0] != '"' || header[^1] != '"' ||
            !Convert.TryFromBase64Chars(header.AsSpan(1, 12), bytes, out var length) || length != bytes.Length ||
            Convert.ToBase64String(bytes) != header[1..^1])
            throw Invalid("Supply the single strong ETag returned for this movie.");
        return bytes;
    }
}
