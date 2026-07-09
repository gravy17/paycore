namespace PayCore.Api.Features.Accounts;

public class WebhookSubscription
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public string Url { get; set; } = default!;

    /// <summary>
    /// Used to compute HMAC-SHA256 signatures on outbound webhook payloads.
    /// Never exposed via API or written to audit logs.
    /// </summary>
    public string Secret { get; set; } = default!;

    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}
