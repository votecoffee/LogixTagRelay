# Roadmap

## LogixTagRelay

1. **Repeatable bench validation.** The [bench manifest and runner](BENCH_VALIDATION.md)
   cover dirty-member writes and readback, DINT ACK/NACK, and implicit reconnect.
   Controller and Studio 5000 acceptance remain separate evidence.
2. **Read-only contract verification.** Add a Contract Editor action that
   compares the saved contract with fresh controller metadata. Report array
   shape, STRING capacity, and UDT layout differences. Compare exact native
   offsets against a known-good live baseline, and report unavailable metadata
   as unverified. Test a UDT layout change that preserves total byte count.
3. **Per-tag read quality.** Extend session diagnostics and the demo with each
   tag's last successful observation and latest read error. Preserve the last
   successful timestamp through failures. Cover partial explicit faults and
   stale implicit images.
4. **Repository skills.** The [repository guide](../AGENTS.md) routes hardware
   validation and code verification to the PowerShell checks and release workflow.

## Separate EtherNet/IP scanner

Adapt the benchmark report for single-device Class 1 capture. Record the
requested 1 ms RPI, actual packet arrival distribution, sequence gaps, dropped
log samples, and CSV completeness under GUI and disk activity.
