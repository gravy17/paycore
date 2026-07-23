using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayCore.Api.Infrastructure.Data;

namespace PayCore.Tests.Integration.Helpers;

/// <summary>
/// Spins up the full application with in-memory databases.
/// Shared across all tests in a collection via IClassFixture.
/// </summary>
public class PayCoreWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            RemoveDbContextRegistrations<PayCoreDbContext>(services);
            RemoveDbContextRegistrations<AuditDbContext>(services);

            services.AddDbContext<PayCoreDbContext>(opts =>
                opts.UseInMemoryDatabase("PayCoreTestDb"));

            services.AddDbContext<AuditDbContext>(opts =>
                opts.UseInMemoryDatabase("AuditTestDb"));
        });
    }

    /// <summary>
    /// Removing only DbContextOptions&lt;T&gt; isn't enough on EF Core 8+: AddDbContext
    /// also registers IDbContextOptionsConfiguration&lt;T&gt;, which lets multiple
    /// AddDbContext calls for the same context compose their configuration together.
    /// Leaving that in place meant the original UseSqlServer(...) delegate from
    /// Program.cs kept running alongside UseInMemoryDatabase(...), configuring two
    /// providers on the same context — hence "only a single database provider
    /// can be registered". Remove every descriptor tied to this context, not just one.
    /// </summary>
    private static void RemoveDbContextRegistrations<TContext>(IServiceCollection services)
        where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<TContext>>();
        services.RemoveAll<TContext>();
    }
}
