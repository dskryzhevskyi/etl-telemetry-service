using System.Text;
using System.Text.Json;
using EtlTracker.Infrastructure.Persistence;
using Xunit;

namespace EtlTracker.Tests;

public sealed class PayloadTruncatorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TruncateToUtf8Bytes_NullOrWhitespace_NormalizesToEmptyJson(string? input)
    {
        var result = PayloadTruncator.TruncateToUtf8Bytes(input, maxBytes: 64);

        Assert.False(result.Truncated);
        Assert.Equal("{}", result.Json);
    }

    [Fact]
    public void TruncateToUtf8Bytes_ExactLimit_DoesNotTruncate()
    {
        const string input = """{"sku":"ABC-123","qty":5}""";
        var exactBytes = Encoding.UTF8.GetByteCount(input);

        var result = PayloadTruncator.TruncateToUtf8Bytes(input, maxBytes: exactBytes);

        Assert.False(result.Truncated);
        Assert.Equal(input, result.Json);
    }

    [Fact]
    public void TruncateToUtf8Bytes_MultiByteUtf8OnBoundary_RespectsLimitAndDoesNotSplitCodePoint()
    {
        const string input = """{"note":"Привет 🚀 тест"}""";
        var fullBytes = Encoding.UTF8.GetByteCount(input);

        for (var limit = 32; limit < fullBytes; limit++)
        {
            var result = PayloadTruncator.TruncateToUtf8Bytes(input, maxBytes: limit);

            Assert.True(result.Truncated);
            Assert.True(
                Encoding.UTF8.GetByteCount(result.Json) <= limit,
                $"Result exceeded {limit} bytes for input length {fullBytes} at limit {limit}.");
            Assert.DoesNotContain('\uFFFD', result.Json);
        }
    }

    [Fact]
    public void TruncateToUtf8Bytes_TinyLimitBelowMinimalEnvelope_ClampsToHardLimit()
    {
        const string input = """{"note":"Привет 🚀 тест"}""";

        var result = PayloadTruncator.TruncateToUtf8Bytes(input, maxBytes: 1);

        Assert.True(result.Truncated);
        Assert.True(Encoding.UTF8.GetByteCount(result.Json) <= 2);
        Assert.DoesNotContain('\uFFFD', result.Json);
    }

    [Fact]
    public void TruncateToUtf8Bytes_LargeValidEnvelopeBudget_ProducesValidJsonWithMetadata()
    {
        var payloadValue = new string('a', 1200);
        var input = "{\"payload\":\"" + payloadValue + "\"}";
        var fullBytes = Encoding.UTF8.GetByteCount(input);
        const int budget = 1024;

        var result = PayloadTruncator.TruncateToUtf8Bytes(input, maxBytes: budget);

        Assert.True(result.Truncated);
        Assert.True(Encoding.UTF8.GetByteCount(result.Json) <= budget);
        Assert.DoesNotContain('\uFFFD', result.Json);

        using var doc = JsonDocument.Parse(result.Json);
        Assert.True(doc.RootElement.GetProperty("_truncated").GetBoolean());
        Assert.Equal(fullBytes, doc.RootElement.GetProperty("originalByteLength").GetInt32());
    }
}