using Microsoft.EntityFrameworkCore;
using PayCore.Api.Features.Webhooks.Models;
using PayCore.Api.Infrastructure.Audit;

namespace PayCore.Api.Infrastructure.Data;

/// <summary>
/// Separate context for audit and observability data.
/// Never enlisted in business transactions — writes here survive rollbacks,
/// so audit records exist even when business operations fail.
/// </summary>
public class AuditDbContext : DbContext
{
    public AuditDbContext(DbContextOptions<AuditDbContext> options) : base(options) { }

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // ── AuditLog ──────────────────────────────────────────────────────
        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.EntityType).HasMaxLength(50).IsRequired();
            e.Property(a => a.Action).HasMaxLength(100).IsRequired();

            // EntityId is NOT a FK — audit log is append-only,
            // not a relational join target
            e.Property(a => a.EntityId).IsRequired();
            e.Property(a => a.Details).HasColumnType("nvarchar(max)").IsRequired();
            e.Property(a => a.OccurredAt).IsRequired();

            // Fast lookup of all events for a given entity
            e.HasIndex(a => new { a.EntityType, a.EntityId });
        });

        // ── WebhookDelivery ───────────────────────────────────────────────
        modelBuilder.Entity<WebhookDelivery>(e =>
        {
            e.HasKey(w => w.Id);
            e.Property(w => w.Payload).HasColumnType("nvarchar(max)").IsRequired();
            e.Property(w => w.CreatedAt).IsRequired();

            e.HasIndex(w => new { w.Delivered, w.AttemptCount });
        });
    }
}
