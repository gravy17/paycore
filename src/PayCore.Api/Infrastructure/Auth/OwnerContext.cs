namespace PayCore.Api.Infrastructure.Auth;

/// <summary>
/// Holds the OwnerId resolved from the API key on the current request.
/// Populated by ApiKeyMiddleware before any controller runs.
/// Scoped per request — inject wherever ownership checks are needed.
/// </summary>
public interface IOwnerContext
{
    string OwnerId { get; }
}

public class OwnerContext : IOwnerContext
{
    public string OwnerId { get; set; } = default!;
}
