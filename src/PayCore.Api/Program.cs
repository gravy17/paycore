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

builder.Services.AddDbContext<PayCoreDbContext>(opts =>
    opts.UseSqlServer(connectionString));

builder.Services.AddDbContext<AuditDbContext>(opts =>
    opts.UseSqlServer(connectionString));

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
    c.AddSecurityDefinition("ApiKey", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Name        = "Authorization",
        Type        = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        In          = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Description = "API key authentication. Format: 'ApiKey {your-key}'"
    });

    c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Reference = new Microsoft.OpenApi.Models.OpenApiReference
                {
                    Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                    Id   = "ApiKey"
                }
            },
            []
        }
    });
});

builder.Services.AddHttpClient("WebhookClient")
    .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(10));

var app = builder.Build();

// ── Middleware pipeline ───────────────────────────────────────────────────
// Order matters: exception handler first, then auth
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<ApiKeyMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "PayCore API v1"));
}

app.UseHttpsRedirection();
app.MapControllers();

// ── Database migration on startup (dev only) ─────────────────────────────
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var payCoreDb   = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();
    var auditDb     = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
    await payCoreDb.Database.MigrateAsync();
    await auditDb.Database.MigrateAsync();
}

await app.RunAsync();

public partial class Program { }
