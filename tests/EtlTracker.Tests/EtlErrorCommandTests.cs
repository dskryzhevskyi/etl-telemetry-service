using System.Text;
using EtlTracker.Core.Contracts;
using EtlTracker.Infrastructure.Persistence;

namespace EtlTracker.Tests;

public sealed class EtlErrorCommandTests
{
    [Fact]
    public void Command_WithRecordKeyAndQuarantineFalse_PreservesQuarantineFalse()
    {
        var command = new RecordEtlErrorCommand(
            RunId: Guid.NewGuid(),
            StageId: Guid.NewGuid(),
            OccurredAt: DateTimeOffset.UtcNow,
            Severity: "warning",
            Quarantine: false,
            Truncated: false,
            ErrorCode: "PRICE_WARN",
            ErrorMessage: "Non-fatal price warning",
            RecordKey: "SKU-1002",
            PayloadJson: """{"sku":"SKU-1002","price":12.5}""",
            ContextJson: """{"source":"feed"}""");

        Assert.False(command.Quarantine);
        Assert.Equal("SKU-1002", command.RecordKey);
    }

    [Fact]
    public void TruncateToUtf8Bytes_OversizedJson_SetsTruncatedAndRespectsByteLimit()
    {
        var largeJson = "{\"payload\":\"" + new string('x', 500) + "\"}";
        const int maxBytes = 64;

        var result = PayloadTruncator.TruncateToUtf8Bytes(largeJson, maxBytes);

        Assert.True(result.Truncated);
        Assert.True(Encoding.UTF8.GetByteCount(result.Json) <= maxBytes);
    }
}