---
name: code-change-verification
description: Select focused LogixTagRelay checks for contract generation, synchronization, browser, emulator, packaging, or native adapter changes.
---

# Code change verification

- For relay or generated contract changes, run the offline tests and the
  relevant generated consumer. Use `scripts/verify-bench.ps1` when the change
  touches bench scenarios or evidence.
- For browser or emulator changes, run the affected host with
  `dotnet run --project tools/<project> -c Release -- --self-test true`.
  Use a full `scripts/verify.ps1` pass when changes cross components.
- For package or public API changes, use `scripts/verify-release.ps1` to
  exercise the API guards and a restored package consumer. Verify shipped
  Windows executables from an extracted archive.
- An OpENer worker/ABI check establishes loading. Record Studio 5000 import and
  native network behavior through the hardware validation handoff.

Report the exact commands and evidence level. Reuse the manual-only release
workflow when a hosted Windows package check is needed.
