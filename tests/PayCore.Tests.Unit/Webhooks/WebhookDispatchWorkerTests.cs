using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Moq.Protected;
using PayCore.Api.Features.Accounts;
using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Features.Webhooks.Models;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Security;
using PayCore.Api.Infrastructure.Workers;
using System.Net;
using Xunit;

namespace PayCore.Tests.Unit.Webhooks;

public class WebhookDispatchWorkerTests : IDisposable
{
    private readonly PayCoreDbContext _payCoreDb;
    private readonly AuditDbContext _auditDb;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _config;
    private readonly HmacSignatureService _hmac = new();

    public WebhookDispatchWorkerTests()
    {
        var payCoreOpts = new DbContextOptionsBuilder<PayCoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var auditOpts = new DbContextOptionsBuilder<AuditDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

        _payCoreDb = new PayCoreDbContext(payCoreOpts);
        _auditDb   = new AuditDbContext(auditOpts);

        var services = new ServiceCollection();
        services.AddSingleton(_payCoreDb);
        services.AddSingleton(_auditDb);
        services.AddSingleton<IHmacSignatureService>(_hmac);
        _scopeFactory = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

        _config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Workers:WebhookDispatch:PollingIntervalSeconds"] = "1",
                ["Workers:WebhookDispatch:MaxAttempts"]            = "3",
                ["Workers:WebhookDispatch:BackoffSeconds:0"]       = "0",  // no delay in tests
                ["Workers:WebhookDispatch:BackoffSeconds:1"]       = "0",
                ["Workers:WebhookDispatch:BackoffSeconds:2"]       = "0",
            })
            .Build();
    }

    [Fact]
    public async Task Dispatch_SuccessfulDelivery_SetsDeliveredTrue()
    {
        var (sub, delivery) = await SeedSubscriptionAndDeliveryAsync();
        var worker = BuildWorker(statusCode: HttpStatusCode.OK);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(150);
        await worker.StopAsync(CancellationToken.None);

        var updated = await _auditDb.WebhookDeliveries.FindAsync(delivery.Id);
        updated!.Delivered.Should().BeTrue();
        updated.StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task Dispatch_FailedDelivery_IncrementsAttemptCount()
    {
        var (_, delivery) = await SeedSubscriptionAndDeliveryAsync();
        var worker = BuildWorker(statusCode: HttpStatusCode.ServiceUnavailable);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(150);
        await worker.StopAsync(CancellationToken.None);

        var updated = await _auditDb.WebhookDeliveries.FindAsync(delivery.Id);
        updated!.Delivered.Should().BeFalse();
        updated.AttemptCount.Should().Be(1);
        updated.FailureReason.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Dispatch_ExhaustedRetries_StopsDispatching()
    {
        var (_, delivery) = await SeedSubscriptionAndDeliveryAsync();

        // Pre-exhaust attempts
        delivery.AttemptCount = 3;
        await _auditDb.SaveChangesAsync();

        var worker = BuildWorker(statusCode: HttpStatusCode.ServiceUnavailable);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(150);
        await worker.StopAsync(CancellationToken.None);

        // AttemptCount should still be 3 — worker ignored it
        var updated = await _auditDb.WebhookDeliveries.FindAsync(delivery.Id);
        updated!.AttemptCount.Should().Be(3);
    }

    [Fact]
    public async Task Dispatch_PayloadSigned_SignatureHeaderPresent()
    {
        var (sub, delivery) = await SeedSubscriptionAndDeliveryAsync();

        string? capturedSignature = null;
        var handlerMock = new Mock<HttpMessageHandler>();
        handlerMock.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((req, _) =>
            {
                capturedSignature = req.Headers
                    .TryGetValues("X-PayCore-Signature", out var vals)
                    ? vals.FirstOrDefault() : null;
            })
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK));

        var httpClient  = new HttpClient(handlerMock.Object);
        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient("WebhookClient")).Returns(httpClient);

        var worker = new WebhookDispatchWorker(
            _scopeFactory, _config, factoryMock.Object,
            NullLogger<WebhookDispatchWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(150);
        await worker.StopAsync(CancellationToken.None);

        capturedSignature.Should().NotBeNullOrEmpty()
            .And.StartWith("sha256=");
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private async Task<(WebhookSubscription sub, WebhookDelivery delivery)>
        SeedSubscriptionAndDeliveryAsync()
    {
        var account = new Account
        {
            Id        = Guid.NewGuid(),
            OwnerId   = "owner",
            Currency  = "NGN",
            Balance   = 0,
            IsActive  = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        _payCoreDb.Accounts.Add(account);

        var sub = new WebhookSubscription
        {
            Id        = Guid.NewGuid(),
            AccountId = account.Id,
            Url       = "https://example.com/webhook",
            Secret    = "test-secret",
            IsActive  = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        _payCoreDb.WebhookSubscriptions.Add(sub);
        await _payCoreDb.SaveChangesAsync();

        var delivery = new WebhookDelivery
        {
            Id                    = Guid.NewGuid(),
            WebhookSubscriptionId = sub.Id,
            TransferId            = Guid.NewGuid(),
            Payload               = "{\"event\":\"transfer.completed\"}",
            AttemptCount          = 0,
            Delivered             = false,
            CreatedAt             = DateTimeOffset.UtcNow
        };
        _auditDb.WebhookDeliveries.Add(delivery);
        await _auditDb.SaveChangesAsync();

        return (sub, delivery);
    }

    private WebhookDispatchWorker BuildWorker(HttpStatusCode statusCode)
    {
        var handlerMock = new Mock<HttpMessageHandler>();
        handlerMock.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(statusCode));

        var httpClient  = new HttpClient(handlerMock.Object);
        var factoryMock = new Mock<IHttpClientFactory>();
        factoryMock.Setup(f => f.CreateClient("WebhookClient")).Returns(httpClient);

        return new WebhookDispatchWorker(
            _scopeFactory, _config, factoryMock.Object,
            NullLogger<WebhookDispatchWorker>.Instance);
    }

    public void Dispose()
    {
        _payCoreDb.Dispose();
        _auditDb.Dispose();
    }
}
