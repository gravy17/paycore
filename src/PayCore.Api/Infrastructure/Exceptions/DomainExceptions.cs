namespace PayCore.Api.Infrastructure.Exceptions;

public class AccountNotFoundException : PayCoreException
{
    public override int StatusCode => 404;
    public override string ErrorType => "account-not-found";
    public override string Title => "Account Not Found";
    public AccountNotFoundException(Guid id)
        : base($"Account '{id}' was not found.") { }
}

public class TransferNotFoundException : PayCoreException
{
    public override int StatusCode => 404;
    public override string ErrorType => "transfer-not-found";
    public override string Title => "Transfer Not Found";
    public TransferNotFoundException(Guid id)
        : base($"Transfer '{id}' was not found.") { }
}

public class WebhookNotFoundException : PayCoreException
{
    public override int StatusCode => 404;
    public override string ErrorType => "webhook-not-found";
    public override string Title => "Webhook Not Found";
    public WebhookNotFoundException(Guid id)
        : base($"Webhook subscription '{id}' was not found.") { }
}

public class InsufficientFundsException : PayCoreException
{
    public override int StatusCode => 422;
    public override string ErrorType => "insufficient-funds";
    public override string Title => "Insufficient Funds";
    public InsufficientFundsException(string currency, decimal available, decimal required)
        : base($"Source account balance of {currency} {available:N2} is insufficient. Required: {currency} {required:N2}.") { }
}

public class AccountInactiveException : PayCoreException
{
    public override int StatusCode => 422;
    public override string ErrorType => "account-inactive";
    public override string Title => "Account Inactive";
    public AccountInactiveException(Guid accountId, string role)
        : base($"The {role} account '{accountId}' is inactive and cannot be used for transfers.") { }
}

public class AccountAlreadyInactiveException : PayCoreException
{
    public override int StatusCode => 422;
    public override string ErrorType => "account-already-inactive";
    public override string Title => "Account Already Inactive";
    public AccountAlreadyInactiveException(Guid accountId)
        : base($"Account '{accountId}' is already inactive.") { }
}

public class SelfTransferException : PayCoreException
{
    public override int StatusCode => 422;
    public override string ErrorType => "self-transfer-not-allowed";
    public override string Title => "Self-Transfer Not Allowed";
    public SelfTransferException()
        : base("Source and destination accounts must be different.") { }
}

public class UnsupportedCurrencyPairException : PayCoreException
{
    public override int StatusCode => 422;
    public override string ErrorType => "unsupported-currency-pair";
    public override string Title => "Unsupported Currency Pair";
    public UnsupportedCurrencyPairException(string from, string to)
        : base($"No exchange rate available for {from} → {to}.") { }
}

public class IdempotencyKeyExpiredException : PayCoreException
{
    public override int StatusCode => 422;
    public override string ErrorType => "idempotency-key-expired";
    public override string Title => "Idempotency Key Expired";
    public IdempotencyKeyExpiredException(string key)
        : base($"The idempotency key '{key}' has expired (>24 hours). Submit a new request with a fresh key.") { }
}

public class ForbiddenException : PayCoreException
{
    public override int StatusCode => 403;
    public override string ErrorType => "forbidden";
    public override string Title => "Forbidden";
    public ForbiddenException(string resource)
        : base($"You do not have permission to access {resource}.") { }
}

public class DuplicateAccountException : PayCoreException
{
    public override int StatusCode => 409;
    public override string ErrorType => "duplicate-account";
    public override string Title => "Account Already Exists";
    public DuplicateAccountException(string ownerId, string currency)
        : base($"Owner '{ownerId}' already has an account in {currency}.") { }
}
