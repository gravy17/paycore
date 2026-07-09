namespace PayCore.Api.Infrastructure.Exceptions;

/// <summary>
/// Base for all known domain exceptions in PayCore.
/// Each subclass maps to a specific HTTP status and RFC 7807 error type.
/// Unhandled exceptions (not inheriting this) become 500s.
/// </summary>
public abstract class PayCoreException : Exception
{
    public abstract int StatusCode { get; }
    public abstract string ErrorType { get; }
    public abstract string Title { get; }

    protected PayCoreException(string message) : base(message) { }
}
