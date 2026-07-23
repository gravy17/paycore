using FluentValidation;
using PayCore.Api.Infrastructure.Exceptions;

namespace PayCore.Api.Features.Accounts.Funding;

public record FundAccountRequest(decimal Amount, string? Narration = null);

public record FundAccountResponse(
    Guid AccountId,
    string Currency,
    decimal AmountCredited,
    decimal NewBalance,
    DateTimeOffset CreditedAt);

/// <summary>
/// Thrown when a funding request targets an inactive account.
/// Distinct from AccountInactiveException, whose message is transfer-specific.
/// </summary>
public class AccountFundingNotAllowedException : PayCoreException
{
    public override int StatusCode => 422;
    public override string ErrorType => "account-inactive";
    public override string Title => "Account Inactive";
    public AccountFundingNotAllowedException(Guid accountId)
        : base($"Account '{accountId}' is inactive and cannot be funded.") { }
}

public class FundAccountRequestValidator : AbstractValidator<FundAccountRequest>
{
    public FundAccountRequestValidator()
    {
        RuleFor(x => x.Amount)
            .GreaterThan(0).WithMessage("Amount must be greater than zero.")
            .LessThanOrEqualTo(1_000_000)
                .WithMessage("Simulated funding is capped at 1,000,000 per request.");

        RuleFor(x => x.Narration)
            .MaximumLength(200).WithMessage("Narration must not exceed 200 characters.");
    }
}
