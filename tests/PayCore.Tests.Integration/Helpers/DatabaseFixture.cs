using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayCore.Api.Infrastructure.Data;
using Xunit;

namespace PayCore.Tests.Integration.Helpers;

/// <summary>
/// Shared fixture — creates the app factory once per test class.
/// Resets both databases before each test via InitializeAsync.
/// </summary>
public class DatabaseFixture : IAsyncLifetime
{
    public PayCoreWebApplicationFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var payCoreDb   = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();
        var auditDb     = scope.ServiceProvider.GetRequiredService<AuditDbContext>();

        await payCoreDb.Database.EnsureDeletedAsync();
        await payCoreDb.Database.EnsureCreatedAsync();
        await auditDb.Database.EnsureDeletedAsync();
        await auditDb.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() => await Factory.DisposeAsync();
}
