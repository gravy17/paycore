using FluentAssertions;
using PayCore.Api.Features.Transfers;
using Xunit;

namespace PayCore.Tests.Unit.Transfers;

public class NarrationGeneratorTests
{
    private static readonly Guid Src  = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Dest = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public void Generate_NarrationProvided_ReturnsAsIs()
    {
        var result = NarrationGenerator.Generate("Custom narration", "USD", 100, Src, Dest);
        result.Should().Be("Custom narration");
    }

    [Fact]
    public void Generate_NarrationOmitted_ReturnsDefaultFormat()
    {
        var result = NarrationGenerator.Generate(null, "USD", 100, Src, Dest);
        result.Should().Contain("USD").And.Contain("100.00");
        result.Should().Contain("aaaaaaaa").And.Contain("bbbbbbbb");
    }

    [Fact]
    public void Generate_CrossCurrency_IncludesBothAmounts()
    {
        var result = NarrationGenerator.Generate(
            null, "USD", 100, Src, Dest,
            sourceCurrency: "NGN", sourceAmount: 150_000);

        result.Should().Contain("USD").And.Contain("100.00");
        result.Should().Contain("NGN").And.Contain("150,000.00");
    }

    [Fact]
    public void Generate_WhitespaceNarration_TreatedAsOmitted()
    {
        var result = NarrationGenerator.Generate("   ", "GBP", 50, Src, Dest);
        result.Should().Contain("GBP").And.Contain("50.00");
    }
}
