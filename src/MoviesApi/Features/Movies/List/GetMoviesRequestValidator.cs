using FastEndpoints;
using MoviesApi.Contracts.Requests;

namespace MoviesApi.Validation;

public sealed class GetMoviesRequestValidator : Validator<GetMoviesRequest>
{
    public GetMoviesRequestValidator()
    {
        RuleFor(x => x.Genre).NotEmpty().MaximumLength(80).When(x => x.Genre is not null);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.YearMin).InclusiveBetween(1000, 9999);
        RuleFor(x => x.YearMax).InclusiveBetween(1000, 9999)
            .GreaterThanOrEqualTo(x => x.YearMin).When(x => x.YearMin.HasValue, ApplyConditionTo.CurrentValidator);
        RuleFor(x => x.Cursor).MaximumLength(1024);
    }
}