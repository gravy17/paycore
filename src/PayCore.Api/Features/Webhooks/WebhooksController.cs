using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PayCore.Api.Infrastructure.Auth;

namespace PayCore.Api.Features.Webhooks;

[ApiController]
[Route("api/accounts/{accountId:guid}/webhooks")]
[Produces("application/json")]
public class WebhooksController : ControllerBase
{
    private readonly IWebhookService _webhooks;
    private readonly IOwnerContext _owner;
    private readonly IValidator<RegisterWebhookRequest> _validator;

    public WebhooksController(
        IWebhookService webhooks,
        IOwnerContext owner,
        IValidator<RegisterWebhookRequest> validator)
    {
        _webhooks  = webhooks;
        _owner     = owner;
        _validator = validator;
    }

    /// <summary>
    /// Register a webhook URL for an account.
    /// Caller must own the account. HTTPS URLs only.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(WebhookSubscriptionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Register(
        Guid accountId, [FromBody] RegisterWebhookRequest request)
    {
        await _validator.ValidateAndThrowAsync(request);
        var response = await _webhooks.RegisterAsync(accountId, request, _owner.OwnerId);
        return StatusCode(StatusCodes.Status201Created, response);
    }

    /// <summary>
    /// Deactivate a webhook subscription. Caller must own the account.
    /// </summary>
    [HttpDelete("{webhookId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Deactivate(Guid accountId, Guid webhookId)
    {
        await _webhooks.DeactivateAsync(accountId, webhookId, _owner.OwnerId);
        return NoContent();
    }
}
