using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PayCore.Api.Infrastructure.Auth;

namespace PayCore.Api.Features.Accounts.Funding;

/// <summary>
/// Simulates money entering an account. Gated by the "Features:AllowSimulatedFunding"
/// config flag — where the flag is false or unset (as in the base appsettings.json,
/// i.e. Production by default), the route 404s as though it doesn't exist, since
/// crediting balances out of nowhere must never be reachable there.
/// </summary>
[ApiController]
[Route("api/accounts")]
[Produces("application/json")]
public class AccountFundingController(
    IAccountFundingService funding,
    IOwnerContext owner,
    IValidator<FundAccountRequest> validator,
    IConfiguration config) : ControllerBase
{
    private readonly IAccountFundingService _funding = funding;
    private readonly IOwnerContext _owner = owner;
    private readonly IValidator<FundAccountRequest> _validator = validator;
    private readonly IConfiguration _config = config;

    /// <summary>Credit an account's balance directly — for testing only. Requires Features:AllowSimulatedFunding = true.</summary>
    [HttpPost("{id:guid}/fund")]
    [ProducesResponseType(typeof(FundAccountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Fund(Guid id, [FromBody] FundAccountRequest request)
    {
        if (!_config.GetValue("Features:AllowSimulatedFunding", false))
            return NotFound();

        await _validator.ValidateAndThrowAsync(request);
        var response = await _funding.FundAsync(id, request, _owner.OwnerId);
        return Ok(response);
    }
}
