using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
            RemoveDescriptor<DbContextOptions<PayCoreDbContext>>(services);
            RemoveDescriptor<DbContextOptions<AuditDbContext>>(services);

            services.AddDbContext<PayCoreDbContext>(opts =>
                opts.UseInMemoryDatabase("PayCoreTestDb"));

            services.AddDbContext<AuditDbContext>(opts =>
                opts.UseInMemoryDatabase("AuditTestDb"));
        });
    }

    private static void RemoveDescriptor<T>(IServiceCollection services)
    {
        var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(T));
        if (descriptor != null) services.Remove(descriptor);
    }
}
