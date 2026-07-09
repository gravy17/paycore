using System.Text.Json;
using PayCore.Api.Infrastructure.Data;

namespace PayCore.Api.Infrastructure.Audit;

public interface IAuditService
{
    /// <summary>
    /// Writes an audit log entry. Always uses AuditDbContext — never
    /// enlisted in business transactions. Failures are swallowed and
    /// logged — they must never break the business flow.
    /// </summary>
    Task LogAsync(string entityType, Guid entityId, string action, object details);
}

public class AuditService : IAuditService
{
    private readonly AuditDbContext _db;
    private readonly ILogger<AuditService> _logger;

    public AuditService(AuditDbContext db, ILogger<AuditService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task LogAsync(string entityType, Guid entityId, string action, object details)
    {
        try
        {
            _db.AuditLogs.Add(new AuditLog
            {
                Id          = Guid.NewGuid(),
                EntityType  = entityType,
                EntityId    = entityId,
                Action      = action,
                Details     = JsonSerializer.Serialize(details, new JsonSerializerOptions
                              {
                                  PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                              }),
                OccurredAt  = DateTimeOffset.UtcNow
            });

            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Audit failures must never propagate — log and continue
            _logger.LogError(ex,
                "Failed to write audit log. EntityType={EntityType}, EntityId={EntityId}, Action={Action}",
                entityType, entityId, action);
        }
    }
}
