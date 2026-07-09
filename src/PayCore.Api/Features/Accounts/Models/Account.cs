namespace PayCore.Api.Features.Accounts.Models;

public class Account
{
    public Guid Id { get; set; }
    public string OwnerId { get; set; } = default!;

    /// <summary>ISO 4217 currency code e.g. "NGN", "USD"</summary>
    public string Currency { get; set; } = default!;

    public decimal Balance { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }

    // Navigation
    public ICollection<WebhookSubscription> WebhookSubscriptions { get; set; } = new List<WebhookSubscription>();
}
