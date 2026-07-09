using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PayCore.Api.Infrastructure.Audit;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Exceptions;

namespace PayCore.Api.Features.Webhooks;

// ── Models ────────────────────────────────────────────────────────────────

public record RegisterWebhookRequest(string Url);

public record WebhookSubscriptionResponse(
    Guid Id,
    Guid AccountId,
    string Url,
    bool IsActive,
    DateTimeOffset CreatedAt);

// ── Validator ─────────────────────────────────────────────────────────────

public class RegisterWebhookRequestValidator : AbstractValidator<RegisterWebhookRequest>
{
    public RegisterWebhookRequestValidator()
    {
        RuleFor(x => x.Url)
            .NotEmpty().WithMessage("Url is required.")
            .MaximumLength(500).WithMessage("Url must not exceed 500 characters.")
            .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var uri)
                         && uri.Scheme == Uri.UriSchemeHttps)
            .WithMessage("Url must be a valid HTTPS URL. HTTP endpoints are not accepted.");
    }
}

// ── Service ───────────────────────────────────────────────────────────────

public interface IWebhookService
{
    Task<WebhookSubscriptionResponse> RegisterAsync(Guid accountId, RegisterWebhookRequest request, string callerId);
    Task DeactivateAsync(Guid accountId, Guid webhookId, string callerId);
}

public class WebhookService : IWebhookService
{
    private readonly PayCoreDbContext _db;
    private readonly IAuditService _audit;

    public WebhookService(PayCoreDbContext db, IAuditService audit)
    {
        _db    = db;
        _audit = audit;
    }

    public async Task<WebhookSubscriptionResponse> RegisterAsync(
        Guid accountId, RegisterWebhookRequest request, string callerId)
    {
        var account = await _db.Accounts.FindAsync(accountId)
            ?? throw new AccountNotFoundException(accountId);

        EnforceOwnership(account, callerId);

        var subscription = new Accounts.WebhookSubscription
        {
            Id        = Guid.NewGuid(),
            AccountId = account.Id,
            Url       = request.Url,
            Secret    = Guid.NewGuid().ToString("N"), // random secret per subscription
            IsActive  = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.WebhookSubscriptions.Add(subscription);
        await _db.SaveChangesAsync();

        await _audit.LogAsync("Webhook", subscription.Id, "WebhookSubscribed", new
        {
            accountId = subscription.AccountId,
            url       = subscription.Url
            // Secret deliberately excluded from audit log
        });

        return MapToResponse(subscription);
    }

    public async Task DeactivateAsync(Guid accountId, Guid webhookId, string callerId)
    {
        var account = await _db.Accounts.FindAsync(accountId)
            ?? throw new AccountNotFoundException(accountId);

        EnforceOwnership(account, callerId);

        var subscription = await _db.WebhookSubscriptions
            .FirstOrDefaultAsync(w => w.Id == webhookId && w.AccountId == accountId)
            ?? throw new WebhookNotFoundException(webhookId);

        subscription.IsActive = false;
        await _db.SaveChangesAsync();

        await _audit.LogAsync("Webhook", subscription.Id, "WebhookDeactivated", new
        {
            accountId = subscription.AccountId,
            url       = subscription.Url
        });
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static void EnforceOwnership(Accounts.Models.Account account, string callerId)
    {
        if (!account.OwnerId.Equals(callerId, StringComparison.Ordinal))
            throw new ForbiddenException($"account '{account.Id}'");
    }

    private static WebhookSubscriptionResponse MapToResponse(Accounts.WebhookSubscription w) =>
        new(w.Id, w.AccountId, w.Url, w.IsActive, w.CreatedAt);
}
