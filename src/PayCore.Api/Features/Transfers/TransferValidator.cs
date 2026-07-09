using FluentValidation;
using PayCore.Api.Features.Transfers.Models;

namespace PayCore.Api.Features.Transfers;

public class CreateTransferRequestValidator : AbstractValidator<CreateTransferRequest>
{
    private static readonly HashSet<string> _validCurrencies =
        new(StringComparer.OrdinalIgnoreCase)
        { "USD", "NGN", "GBP", "EUR", "GHS", "KES" };

    public CreateTransferRequestValidator()
    {
        RuleFor(x => x.IdempotencyKey)
            .NotEmpty().WithMessage("IdempotencyKey is required.")
            .MaximumLength(100).WithMessage("IdempotencyKey must not exceed 100 characters.");

        RuleFor(x => x.SourceAccountId)
            .NotEmpty().WithMessage("SourceAccountId is required.");

        RuleFor(x => x.DestinationAccountId)
            .NotEmpty().WithMessage("DestinationAccountId is required.")
            .NotEqual(x => x.SourceAccountId)
            .WithMessage("DestinationAccountId must differ from SourceAccountId.");

        RuleFor(x => x.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .Length(3).WithMessage("Currency must be a 3-character ISO 4217 code.")
            .Must(c => _validCurrencies.Contains(c))
            .WithMessage(x => $"Currency '{x.Currency}' is not supported.");

        RuleFor(x => x.Amount)
            .GreaterThan(0).WithMessage("Amount must be greater than zero.");

        RuleFor(x => x.Narration)
            .MaximumLength(500).When(x => x.Narration is not null)
            .WithMessage("Narration must not exceed 500 characters.");
    }
}
