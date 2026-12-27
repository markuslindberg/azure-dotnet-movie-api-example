using MoviesApi.Contracts.Data;

namespace MoviesApi.Validation;

public sealed class MovieInputValidator : AbstractValidator<MovieInput>
{
    public MovieInputValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Year).InclusiveBetween(1000, 9999);
        RuleFor(x => x.Runtime).InclusiveBetween(1, 1440);
        RuleFor(x => x.Rating).InclusiveBetween(0, 10);
        RuleFor(x => x.Genres).Must(x => x is { Length: <= 20 }).WithMessage("Supply up to 20 genres.");
        RuleFor(x => x.Directors).Must(x => x is { Length: <= 30 }).WithMessage("Supply up to 30 directors.");
        RuleFor(x => x.Characters).Must(x => x is { Length: <= 500 }).WithMessage("Supply up to 500 characters.");
        RuleForEach(x => x.Genres).Must(x => x is { Id: not null, Name: null }
            || x is { Id: null, Name.Length: <= 80 } && !string.IsNullOrWhiteSpace(x.Name))
            .WithMessage("Supply a genre ID or a name up to 80 characters.");
        RuleForEach(x => x.Directors).Must(ValidPerson).WithMessage("Invalid director reference.");
        RuleForEach(x => x.Characters).NotNull().ChildRules(c =>
        {
            c.RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
            c.RuleFor(x => x.Role).NotEmpty().MaximumLength(100);
            c.RuleFor(x => x.Actor).Must(ValidPerson).WithMessage("Invalid actor reference.");
        });
    }

    private static bool ValidPerson(PersonInput? person) => person switch
    {
        { Id: not null, Name: null, Key: null, Ref: null } => true,
        { Id: null, Name: null, Key: null, Ref: { Length: <= 50 } reference } => !string.IsNullOrWhiteSpace(reference),
        { Id: null, Name: { Length: <= 150 } name, Ref: null } =>
            !string.IsNullOrWhiteSpace(name) && (person.Key is null ||
                person.Key.Length <= 50 && !string.IsNullOrWhiteSpace(person.Key)),
        _ => false
    };
}