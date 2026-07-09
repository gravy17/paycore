using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PayCore.Api.Features.Transfers.Models;
using PayCore.Api.Infrastructure.Auth;

namespace PayCore.Api.Features.Transfers;

[ApiController]
[Route("api/transfers")]
[Produces("application/json")]
public class TransfersController : ControllerBase
{
    private readonly ITransferService _transfers;
    private readonly IOwnerContext _owner;
    private readonly IValidator<CreateTransferRequest> _validator;

    public TransfersController(
        ITransferService transfers,
        IOwnerContext owner,
        IValidator<CreateTransferRequest> validator)
    {
        _transfers = transfers;
        _owner     = owner;
        _validator = validator;
    }

    /// <summary>
    /// Initiate a transfer. Accepted immediately (202) and processed asynchronously.
    /// Supply a unique idempotencyKey per intended transfer — duplicate keys within
    /// 24 hours return the original transfer unchanged (200).
    /// Caller must own the source account.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(TransferResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(TransferResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create([FromBody] CreateTransferRequest request)
    {
        await _validator.ValidateAndThrowAsync(request);
        var (response, isNew) = await _transfers.InitiateAsync(request, _owner.OwnerId);
        return isNew ? Accepted(response) : Ok(response);
    }

    /// <summary>
    /// Get transfer status and details.
    /// Caller must own either the source or destination account.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(TransferResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id)
    {
        var transfer = await _transfers.GetByIdAsync(id, _owner.OwnerId);
        return Ok(transfer);
    }
}
