using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PayCore.Api.Features.Transfers.ExchangeRates;
using PayCore.Api.Infrastructure.Audit;
using PayCore.Api.Infrastructure.Auth;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Middleware;
using PayCore.Api.Infrastructure.Security;
using PayCore.Api.Infrastructure.Workers;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ── Logging ───────────────────────────────────────────────────────────────
builder.Host.UseSerilog((ctx, cfg) =>
    cfg.ReadFrom.Configuration(ctx.Configuration)
       .Enrich.FromLogContext()
       .WriteTo.Console(outputTemplate:
           "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}"));

// ── Database ──────────────────────────────────────────────────────────────
var connectionString = builder.Configuration.GetConnectionString("PayCoreDb")
    ?? throw new InvalidOperationException("Connection string 'PayCoreDb' not found.");

var dbProvider = builder.Configuration.GetValue("Database:Provider", "SqlServer")!;

void ConfigureProvider(DbContextOptionsBuilder opts)
{
    switch (dbProvider)
    {
        case "SqlServer":
            opts.UseSqlServer(connectionString, sql =>
                sql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(30),
                    errorNumbersToAdd: null));
            break;

        case "Postgres":
            opts.UseNpgsql(connectionString, npgsql =>
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(30),
                    errorCodesToAdd: null));
            break;

        default:
            throw new InvalidOperationException(
                $"Unknown Database:Provider '{dbProvider}'. Expected 'SqlServer' or 'Postgres'.");
    }
}

builder.Services.AddDbContext<PayCoreDbContext>(ConfigureProvider);
builder.Services.AddDbContext<AuditDbContext>(ConfigureProvider);

// ── Auth ──────────────────────────────────────────────────────────────────
// OwnerContext is scoped — holds the resolved OwnerId for the current request
builder.Services.AddScoped<OwnerContext>();
builder.Services.AddScoped<IOwnerContext>(sp => sp.GetRequiredService<OwnerContext>());
builder.Services.AddScoped<IApiKeyService, ApiKeyService>();

// ── Application Services ──────────────────────────────────────────────────
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IHmacSignatureService, HmacSignatureService>();
builder.Services.AddScoped<IExchangeRateService, StubExchangeRateService>();

builder.Services.AddScoped<PayCore.Api.Features.Accounts.IAccountService,
                            PayCore.Api.Features.Accounts.AccountService>();
builder.Services.AddScoped<PayCore.Api.Features.Transfers.ITransferService,
                            PayCore.Api.Features.Transfers.TransferService>();
builder.Services.AddScoped<PayCore.Api.Features.Webhooks.IWebhookService,
                            PayCore.Api.Features.Webhooks.WebhookService>();
builder.Services.AddScoped<PayCore.Api.Features.Accounts.Funding.IAccountFundingService,
                            PayCore.Api.Features.Accounts.Funding.AccountFundingService>();

// ── Background Workers ────────────────────────────────────────────────────
builder.Services.AddHostedService<TransferProcessorWorker>();
builder.Services.AddHostedService<WebhookDispatchWorker>();

// ── Validation ────────────────────────────────────────────────────────────
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

// ── HTTP / Controllers ────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new()
    {
        Title       = "PayCore API",
        Version     = "v1",
        Description = "Payments processing API demonstrating idempotency, async processing, " +
                      "HMAC-signed webhooks, and dual-context audit logging."
    });

    // Document the ApiKey auth scheme in Swagger
    c.AddSecurityDefinition("ApiKey", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Name        = "Authorization",
        Type        = Microsoft.OpenApi.SecuritySchemeType.ApiKey,
        In          = Microsoft.OpenApi.ParameterLocation.Header,
        Description = "API key authentication. Format: 'ApiKey {your-key}'"
    });

    // Swashbuckle.AspNetCore 10+ (Microsoft.OpenApi 2.x) requires the requirement to be built
    // from a reference resolved against the OpenApiDocument, rather than a bare Reference object.
    c.AddSecurityRequirement(document => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("ApiKey", document)] = []
    });
});

builder.Services.AddHttpClient("WebhookClient")
    .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(10));

var app = builder.Build();

// ── Middleware pipeline ───────────────────────────────────────────────────
// Order matters. Static assets (homepage, docs, Postman files) and Swagger
// are public documentation surfaces — they must run BEFORE ApiKeyMiddleware,
// or every JS/CSS/JSON asset they depend on gets 401'd, which is what was
// causing the blank page at /swagger/index.html.
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseHttpsRedirection();

app.UseDefaultFiles();   // serves wwwroot/index.html at "/"
app.UseStaticFiles();    // serves wwwroot/** (docs, postman collection, css)

app.UseSwagger();
app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "PayCore API v1"));

app.UseMiddleware<ApiKeyMiddleware>();
app.MapControllers();

// ── Database migration on startup (dev only) ─────────────────────────────
if (!app.Environment.IsProduction())
{
    using var scope = app.Services.CreateScope();
    var payCoreDb   = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();
    var auditDb     = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
    await payCoreDb.Database.MigrateAsync();
    await auditDb.Database.MigrateAsync();
}

await app.RunAsync();

public partial class Program { }
