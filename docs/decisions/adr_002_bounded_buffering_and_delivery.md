# ADR 002: Bounded Channel Buffering with Best-Effort Background Flushes

- **Status:** Accepted
- **Context:** ETL workers and ingestion callers need a way to buffer error/quarantine commands in memory to batch writes and apply backpressure without unbounded heap growth.
- **Decision:** Implement `BufferedErrorTracker` as a `BackgroundService` backed by a bounded `Channel<RecordEtlErrorCommand>` (`BoundedChannelFullMode.Wait`), flushing by `BatchSize` or `FlushInterval` and draining remaining items on shutdown within `ShutdownDrainTimeout`. If a flush fails with a non-cancellation exception, log the error and clear the batch rather than retrying indefinitely in memory.
- **Consequences:**
  - *Pros:* Provides backpressure when producers outpace flushes, batches writes for higher throughput, and attempts a bounded drain during graceful shutdown.
  - *Cons:* Background flushes are best-effort rather than durable across process crashes or prolonged database outages, and bounding only item count does not cap total byte size of large JSON payloads.
- **When to Revisit:** If requirements shift from telemetry visibility to strict zero-loss error persistence (which would call for durable outbox/queue storage and explicit dead-letter handling), or if large payloads make byte-aware buffer accounting necessary.