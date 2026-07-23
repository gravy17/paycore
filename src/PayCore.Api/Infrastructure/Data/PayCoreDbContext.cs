using Microsoft.EntityFrameworkCore;
using PayCore.Api.Features.Accounts;
using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Features.Transfers.Models;
using PayCore.Api.Infrastructure.Auth;

namespace PayCore.Api.Infrastructure.Data;

public class PayCoreDbContext : DbContext
{
    public PayCoreDbContext(DbContextOptions<PayCoreDbContext> options) : base(options) { }

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // ── Account ──────────────────────────────────────────────────────
        modelBuilder.Entity<Account>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.OwnerId).HasMaxLength(100).IsRequired();
            e.Property(a => a.Currency).HasMaxLength(3).IsRequired();
            e.Property(a => a.Balance).HasColumnType("decimal(18,4)").IsRequired();
            e.Property(a => a.IsActive).HasDefaultValue(true);
            e.Property(a => a.CreatedAt).IsRequired();

            // Supports future uniqueness per owner+currency and fast owner lookups
            e.HasIndex(a => new { a.OwnerId, a.Currency }).IsUnique();

            e.HasMany(a => a.WebhookSubscriptions)
             .WithOne()
             .HasForeignKey(w => w.AccountId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Transfer ─────────────────────────────────────────────────────
        modelBuilder.Entity<Transfer>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.IdempotencyKey).HasMaxLength(100).IsRequired();
            e.Property(t => t.Currency).HasMaxLength(3).IsRequired();
            e.Property(t => t.Amount).HasColumnType("decimal(18,4)").IsRequired();
            e.Property(t => t.SourceAmount).HasColumnType("decimal(18,4)").IsRequired();
            e.Property(t => t.DestinationAmount).HasColumnType("decimal(18,4)").IsRequired();

            // 6 decimal places for FX rate precision
            e.Property(t => t.ConversionRate).HasColumnType("decimal(18,6)");

            e.Property(t => t.Narration).HasMaxLength(500).IsRequired();
            e.Property(t => t.FailureReason).HasMaxLength(1000);

            // Status stored as string — human-readable in DB, resilient to enum reordering
            e.Property(t => t.Status)
             .HasConversion<string>()
             .HasMaxLength(20)
             .IsRequired();

            e.Property(t => t.CreatedAt).IsRequired();

            // DB-level uniqueness backstop for idempotency keys
            e.HasIndex(t => t.IdempotencyKey).IsUnique();

            // Support transfer list filters
            e.HasIndex(t => t.SourceAccountId);
            e.HasIndex(t => t.DestinationAccountId);
            e.HasIndex(t => t.Status);
        });


        // ── ApiKey ────────────────────────────────────────────────────────
        modelBuilder.Entity<ApiKey>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.OwnerId).HasMaxLength(200).IsRequired();
            e.Property(a => a.KeyHash).HasMaxLength(64).IsRequired();
            e.Property(a => a.CreatedAt).IsRequired();
            // Fast lookup by hash on every authenticated request
            e.HasIndex(a => a.KeyHash).IsUnique();
        });

                // ── WebhookSubscription ───────────────────────────────────────────
        modelBuilder.Entity<WebhookSubscription>(e =>
        {
            e.HasKey(w => w.Id);
            e.Property(w => w.Url).HasMaxLength(500).IsRequired();
            e.Property(w => w.Secret).HasMaxLength(200).IsRequired();
            e.Property(w => w.IsActive).HasDefaultValue(true);
            e.Property(w => w.CreatedAt).IsRequired();
        });
    }
}
