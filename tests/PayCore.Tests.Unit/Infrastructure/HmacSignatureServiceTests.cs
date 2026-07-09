using FluentAssertions;
using PayCore.Api.Infrastructure.Security;
using Xunit;

namespace PayCore.Tests.Unit.Infrastructure;

public class HmacSignatureServiceTests
{
    private readonly HmacSignatureService _sut = new();

    [Fact]
    public void Sign_SamePayloadAndSecret_ReturnsSameSignature()
    {
        var sig1 = _sut.Sign("secret", "payload");
        var sig2 = _sut.Sign("secret", "payload");
        sig1.Should().Be(sig2);
    }

    [Fact]
    public void Sign_DifferentSecret_ReturnsDifferentSignature()
    {
        var sig1 = _sut.Sign("secret-a", "payload");
        var sig2 = _sut.Sign("secret-b", "payload");
        sig1.Should().NotBe(sig2);
    }

    [Fact]
    public void Sign_DifferentPayload_ReturnsDifferentSignature()
    {
        var sig1 = _sut.Sign("secret", "payload-a");
        var sig2 = _sut.Sign("secret", "payload-b");
        sig1.Should().NotBe(sig2);
    }

    [Fact]
    public void Sign_ResultPrefixedWithSha256()
    {
        var sig = _sut.Sign("secret", "payload");
        sig.Should().StartWith("sha256=");
    }

    [Fact]
    public void Verify_ValidSignature_ReturnsTrue()
    {
        var sig    = _sut.Sign("secret", "payload");
        var result = _sut.Verify("secret", "payload", sig);
        result.Should().BeTrue();
    }

    [Fact]
    public void Verify_TamperedPayload_ReturnsFalse()
    {
        var sig    = _sut.Sign("secret", "original-payload");
        var result = _sut.Verify("secret", "tampered-payload", sig);
        result.Should().BeFalse();
    }

    [Fact]
    public void Verify_WrongSecret_ReturnsFalse()
    {
        var sig    = _sut.Sign("correct-secret", "payload");
        var result = _sut.Verify("wrong-secret", "payload", sig);
        result.Should().BeFalse();
    }

    [Fact]
    public void Verify_InvalidSignatureFormat_ReturnsFalse()
    {
        var result = _sut.Verify("secret", "payload", "not-a-valid-signature");
        result.Should().BeFalse();
    }
}
