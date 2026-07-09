using FluentValidation;
using PayCore.Api.Features.Accounts.Models;

namespace PayCore.Api.Features.Accounts;

public class CreateAccountRequestValidator : AbstractValidator<CreateAccountRequest>
{
    // ISO 4217 codes supported by the stub exchange rate service
    private static readonly HashSet<string> _validCurrencies =
        new(StringComparer.OrdinalIgnoreCase)
        { "USD", "NGN", "GBP", "EUR", "GHS", "KES" };

    public CreateAccountRequestValidator()
    {
        RuleFor(x => x.OwnerId)
            .NotEmpty().WithMessage("OwnerId is required.")
            .MaximumLength(100).WithMessage("OwnerId must not exceed 100 characters.");

        RuleFor(x => x.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .Length(3).WithMessage("Currency must be a 3-character ISO 4217 code.")
            .Must(c => _validCurrencies.Contains(c))
            .WithMessage(x => $"Currency '{x.Currency}' is not supported. Supported: {string.Join(", ", _validCurrencies)}.");
    }
}

public class PatchAccountRequestValidator : AbstractValidator<PatchAccountRequest>
{
    public PatchAccountRequestValidator()
    {
        RuleFor(x => x.IsActive)
            .Equal(false).WithMessage("Only deactivation (IsActive: false) is supported via PATCH.");
    }
}
