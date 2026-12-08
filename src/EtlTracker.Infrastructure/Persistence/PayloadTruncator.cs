using System.Text;
using System.Text.Json;

namespace EtlTracker.Infrastructure.Persistence;

/// <summary>
/// Safely truncates JSON payload strings to a UTF-8 byte budget and reports whether truncation occurred.
/// </summary>
public static class PayloadTruncator
{
    /// <summary>Default maximum payload size in UTF-8 bytes (32 KiB).</summary>
    public const int DefaultMaxBytes = 32 * 1024;

    /// <summary>
    /// Ensures <paramref name="payloadJson"/> fits within <paramref name="maxBytes"/> in UTF-8 encoding.
    /// </summary>
    /// <param name="payloadJson">Raw JSON payload string; null or whitespace normalizes to "{}".</param>
    /// <param name="maxBytes">Maximum allowed UTF-8 byte length; must be greater than 0.</param>
    /// <returns>Normalized JSON string and a flag indicating whether the payload was truncated.</returns>
    public static (string Json, bool Truncated) TruncateToUtf8Bytes(
        string? payloadJson,
        int maxBytes = DefaultMaxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return ("{}", false);
        }

        int byteCount = Encoding.UTF8.GetByteCount(payloadJson);
        if (byteCount <= maxBytes)
        {
            return (payloadJson, false);
        }

        // Fallback when raw string exceeds budget: emit a compact valid JSON envelope so jsonb insert never fails.
        string rawSnippet = TrimUtf8ByBytes(payloadJson, Math.Max(64, maxBytes / 2));
        string fallbackJson = JsonSerializer.Serialize(new
        {
            _truncated = true,
            originalByteLength = byteCount,
            maxBytes,
            preview = rawSnippet
        });

        if (Encoding.UTF8.GetByteCount(fallbackJson) <= maxBytes)
        {
            return (fallbackJson, true);
        }

        // Hard safety clamp if maxBytes is very small (e.g., < 256 bytes).
        int hardLimit = Math.Max(2, maxBytes);
        string minimalEnvelope = """{"_truncated":true}""";
        if (Encoding.UTF8.GetByteCount(minimalEnvelope) <= hardLimit)
        {
            return (minimalEnvelope, true);
        }

        return (TrimUtf8ByBytes(minimalEnvelope, hardLimit), true);
    }

    private static string TrimUtf8ByBytes(string value, int maxBytes)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length <= maxBytes)
        {
            return value;
        }

        int length = maxBytes;
        // Avoid cutting inside a multi-byte UTF-8 sequence (continuation bytes have top bits 10xxxxxx -> 0x80..0xBF).
        while (length > 0 && (bytes[length - 1] & 0b1100_0000) == 0b1000_0000)
        {
            length--;
        }

        // If we stopped right on a multi-byte lead byte (11xxxxxx), step back before it so the sequence isn't split.
        if (length > 0 && (bytes[length - 1] & 0b1100_0000) == 0b1100_0000)
        {
            length--;
        }

        return Encoding.UTF8.GetString(bytes, 0, Math.Max(0, length));
    }
}