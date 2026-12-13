# Performance and Memory

The service is designed around batching, bounded concurrency, and byte-aware payload handling so error/quarantine reporting stays lightweight under high-volume ETL runs.

---

## Batch Ingestion via PostgreSQL Binary `COPY`

`EtlRunErrorRepository.AddErrorsBatchAsync` writes error and quarantine batches using `BeginBinaryImportAsync` (`COPY ... FROM STDIN (FORMAT BINARY)`):
- Avoids per-row SQL statement overhead and parameter binding repetition when an ETL stage quarantines hundreds or thousands of malformed rows.
- Normalizes `ErrorCode`, `RecordKey`, `Severity`, and JSONB payloads (`PayloadJson`, `ContextJson`) before writing each row to the binary stream.
- Treats an empty batch as a no-op so callers do not need empty-collection guards.

---

## Bounded Buffering and Backpressure

`BufferedErrorTracker` wraps a `Channel<RecordEtlErrorCommand>` created with `BoundedChannelOptions(options.Capacity)` and `BoundedChannelFullMode.Wait`:
- **Backpressure**: When the channel reaches `Capacity`, `EnqueueAsync` awaits capacity rather than growing memory without bound. `TryEnqueue` remains available for non-blocking call sites.
- **Batch + Interval Flushing**: `ExecuteAsync` accumulates items up to `BatchSize` or flushes non-empty partial batches on `FlushInterval` (`PeriodicTimer`), balancing throughput and latency.

### Memory Ceiling Caveat
A channel bounded only by item count caps the *number* of queued commands, not total heap bytes. Because `RecordEtlErrorCommand` carries strings (`PayloadJson`, `ContextJson`, `ErrorMessage`, `ErrorCode`, `RecordKey`), a small queue of large payloads can still consume significant memory.

---

## UTF-8 Byte-Safe Payload Truncation

`PayloadTruncator.TruncateToUtf8Bytes` enforces a UTF-8 byte budget (`DefaultMaxBytes = 32 KiB` by default):
- Counts UTF-8 bytes (`Encoding.UTF8.GetByteCount`) rather than UTF-16 `char` count.
- Trims multi-byte sequences without splitting UTF-8 lead/continuation bytes or emitting replacement characters (`\uFFFD`).
- Wraps oversized payloads in a structured JSON object (`_truncated`, `originalByteLength`, `maxBytes`, `preview`) so `jsonb` insertion does not fail due to size or cut JSON syntax, with a hard clamp for very small budgets.