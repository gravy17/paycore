using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PayCore.Api.Infrastructure.Data;

namespace PayCore.Api.Infrastructure.Auth;

public interface IApiKeyService
{
    /// <summary>
    /// Generates a new cryptographically random API key, persists its hash
    /// against the given OwnerId, and returns the raw key (shown once only).
    /// </summary>
    Task<string> GenerateAsync(string ownerId);

    /// <summary>
    /// Resolves a raw API key to its OwnerId.
    /// Returns null if the key is not recognised.
    /// </summary>
    Task<string?> ResolveOwnerIdAsync(string rawKey);
}

public class ApiKeyService : IApiKeyService
{
    private readonly PayCoreDbContext _db;

    public ApiKeyService(PayCoreDbContext db) => _db = db;

    public async Task<string> GenerateAsync(string ownerId)
    {
        // 32 random bytes → 64-char hex string
        var rawKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var hash   = Hash(rawKey);

        _db.ApiKeys.Add(new ApiKey
        {
            Id        = Guid.NewGuid(),
            OwnerId   = ownerId,
            KeyHash   = hash,
            CreatedAt = DateTimeOffset.UtcNow
        });

        await _db.SaveChangesAsync();
        return rawKey;
    }

    public async Task<string?> ResolveOwnerIdAsync(string rawKey)
    {
        var hash = Hash(rawKey);
        var key  = await _db.ApiKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(k => k.KeyHash == hash);

        return key?.OwnerId;
    }

    private static string Hash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
