# Roadmap

## LogixTagRelay

1. **Repeatable bench validation.** Turn the [validation checklist](VALIDATION.md)
   into a shared sanitized test manifest for the emulator and authorized
   controller tests. Record controller, firmware, route, build, and results by
   case. Cover dirty-member writes and readback, DINT ACK/NACK, and implicit
   reconnect. Keep emulator, Studio 5000 import, and live results identifiable.
2. **Read-only contract verification.** Add a Contract Editor action that
   compares the saved contract with fresh controller metadata. Report array
   shape, STRING capacity, and UDT layout differences. Compare exact native
   offsets against a known-good live baseline, and report unavailable metadata
   as unverified. Test a UDT layout change that preserves total byte count.
3. **Per-tag read quality.** Extend session diagnostics and the demo with each
   tag's last successful observation and latest read error. Preserve the last
   successful timestamp through failures. Cover partial explicit faults and
   stale implicit images.
4. **Repository skills.** Adapt the hardware validation handoff and code change
   verification skills to the existing PowerShell checks and manual release
   workflow.

Credit Sergio Gallegos and the
[rust-ethernet-ip contributors](https://github.com/sergiogallegos/rust-ethernet-ip)
in the README's Contributing section alongside the corresponding implementation.

## Separate EtherNet/IP scanner

Adapt the benchmark report for single-device Class 1 capture. Record the
requested 1 ms RPI, actual packet arrival distribution, sequence gaps, dropped
log samples, and CSV completeness under GUI and disk activity.
