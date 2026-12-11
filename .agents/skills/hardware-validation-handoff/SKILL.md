---
name: hardware-validation-handoff
description: Prepare or record LogixTagRelay controller, Studio 5000 import, or bench acceptance using the shared validation manifest and traceable results.
---

# Hardware validation handoff

Use [bench validation](../../../docs/BENCH_VALIDATION.md) and its manifest to
identify the contract, cases, and required evidence. Run the emulator bench
first when it covers the affected behavior.

Record the exact controller, firmware, route, source contract and package
build. A live run requires authorization for that controller and for the
specific fixture writes. Record starting values and how they will be
restored. Treat uncertain writes as unresolved and verify readback before
any further command. Use the operator's approved commissioning process
for imports, module edits, and deliberate interruptions.

Keep unredacted receipts and captures under ignored `.local/validation/`.
Use [the bench reviewer](../../../docs/BENCH_VALIDATION.md#record-and-review-acceptance)
to initialize and review hardware results against the offline receipt.
Record emulator, Studio 5000, and native controller results separately. A
skipped case stays `not-run`.
