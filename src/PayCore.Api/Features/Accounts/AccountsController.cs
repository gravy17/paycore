using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Infrastructure.Auth;

namespace PayCore.Api.Features.Accounts;

[ApiController]
[Route("api/accounts")]
[Produces("application/json")]
public class AccountsController : ControllerBase
{
    private readonly IAccountService _accounts;
    private readonly IOwnerContext _owner;
    private readonly IValidator<CreateAccountRequest> _createValidator;
    private readonly IValidator<PatchAccountRequest> _patchValidator;

    public AccountsController(
        IAccountService accounts,
        IOwnerContext owner,
        IValidator<CreateAccountRequest> createValidator,
        IValidator<PatchAccountRequest> patchValidator)
    {
        _accounts        = accounts;
        _owner           = owner;
        _createValidator = createValidator;
        _patchValidator  = patchValidator;
    }

    /// <summary>
    /// Create a new account. This is the only unauthenticated endpoint.
    /// The response includes a one-time API key — store it securely, it will not be shown again.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(CreateAccountResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create([FromBody] CreateAccountRequest request)
    {
        await _createValidator.ValidateAndThrowAsync(request);
        var response = await _accounts.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    /// <summary>Get account details and current balance.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(AccountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id)
    {
        var account = await _accounts.GetByIdAsync(id, _owner.OwnerId);
        return Ok(account);
    }

    /// <summary>Deactivate an account. Deactivated accounts cannot send or receive transfers.</summary>
    [HttpPatch("{id:guid}")]
    [ProducesResponseType(typeof(AccountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Patch(Guid id, [FromBody] PatchAccountRequest request)
    {
        await _patchValidator.ValidateAndThrowAsync(request);
        var account = await _accounts.DeactivateAsync(id, _owner.OwnerId);
        return Ok(account);
    }

    /// <summary>List transfers for an account with optional filters.</summary>
    [HttpGet("{id:guid}/transfers")]
    [ProducesResponseType(typeof(PagedResult<TransferResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTransfers(
        Guid id,
        [FromQuery] string? status   = null,
        [FromQuery] string? currency = null,
        [FromQuery] DateTimeOffset? from     = null,
        [FromQuery] DateTimeOffset? to       = null,
        [FromQuery] int page     = 1,
        [FromQuery] int pageSize = 20)
    {
        var filters = new TransferFilterParams(status, currency, from, to, page, pageSize);
        var result  = await _accounts.GetTransfersAsync(id, filters, _owner.OwnerId);
        return Ok(result);
    }
}
