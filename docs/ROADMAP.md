# Roadmap

## LogixTagRelay

1. **Repeatable bench validation.** The [bench manifest and runner](BENCH_VALIDATION.md)
   cover dirty-member writes and readback, DINT ACK/NACK, and implicit reconnect.
   The runner can export a [Motion bench kit](BENCH_VALIDATION.md#export-the-motion-bench-kit)
   with the matched routine, AOI, configs, and file hashes.
   The [acceptance reviewer](BENCH_VALIDATION.md#record-and-review-acceptance)
   ties separate controller and Studio 5000 results to the offline receipt.
2. **Read-only contract verification.** The [Contract Editor check](CONTRACT_PROJECTS.md#verify-against-the-plc)
   compares the selection with fresh controller metadata and can use a
   known-good live layout to detect changes that preserve total byte count.
   [L5X comparison](CONTRACT_PROJECTS.md#compare-with-an-l5x-export) checks
   the mapped schema and declared access before a controller connection.
   [Command-line verification](CONTRACT_PROJECTS.md#verify-an-export-from-the-command-line)
   provides JSON and exit codes for automated checks.
3. **Per-tag read quality.** [Session diagnostics](HOSTING_AND_RECOVERY.md#unified-diagnostics)
   and the motion demo expose each tag's last successful observation and latest
   read error. Tests cover addressed explicit faults and stale implicit images.
4. **Repository skills.** The [repository guide](../AGENTS.md) routes hardware
   validation and code verification to the PowerShell checks and release workflow.

## Separate EtherNet/IP scanner

The [GUI qualification summary](https://github.com/votecoffee/EthernetIPWorkbench/blob/main/docs/OPERATIONS.md#review-saved-gui-qualification-runs)
reports requested and negotiated intervals, observed packet arrival
percentiles, sequence gaps, writer loss, and reconciled CSV rows. Record GUI
activity and disk conditions during the physical 1 ms bench run.
