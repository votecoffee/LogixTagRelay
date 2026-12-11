# Bench validation

The [bench manifest](bench-validation.json) identifies the fixtures, the checks,
and the expected observations. Use the same case IDs in offline and controller
reports. The motion, trigger, and reconnect cases use
[Motion.L5X](../samples/EmulationDemo/Motion.L5X) and its generated configuration.

## Run locally

On a Windows x64 build with the native bridge available, run:

```powershell
./scripts/verify-bench.ps1 -NoBuild
```

Run [the normal verification](RELEASING.md#build-and-verify) first if you do not
have Release binaries. Omit `-NoBuild` to rebuild the managed test and emulator
projects. The runner starts the emulator self-test on an ephemeral loopback
port. It writes `bench-receipt.json` and the suite logs under
`.local/validation/`. The receipt keeps fixture hashes, case IDs, the Git
commit and working-tree state, and the exit code for each suite. Controller
and Studio 5000 results start as `not-run`.

## Export the Motion bench kit

```powershell
./scripts/verify-bench.ps1 -ExportMotionKit
```

After the six cases pass, this also writes `motion-kit.zip` alongside the
receipt. It contains the generated Motion model, timed and triggered configs,
routine, merge AOI, module settings, and fixture instructions. The runner
checks that the generated config pair matches the Motion fixture and records
the archive and member hashes in `bench-receipt.json`. This kit covers the five
Motion cases. Use the [bidirectional sample](../samples/BidirectionalDemo)
for `dirty-member`.

## Run the corresponding controller cases

Use an approved bench controller and dedicated fixture tags. Confirm the exact
write scope, capture starting values, and agree on a restore procedure. The
sample project addresses are placeholders. Keep private plant details in the
local receipt.

| Case | Controller procedure |
| --- | --- |
| `explicit-motion` | Create the tag declarations from the Motion catalog in the bench project. Arrange bench logic or a manual input to mirror command 3 to actual position and set InPosition. Read back both fields through the contract. |
| `dirty-member` | Use the bidirectional fixture and grouped UDT configuration. Set `Machine.Setpoint` to 25 and independently set `Machine.Counts[2]` to 99 on the PLC. Confirm only the setpoint was written and both values read back correctly. |
| `trigger-ack` | Load the triggered motion configuration. Hold a nonzero request until handled. Confirm the data is updated before the positive response and exact handled mirror. |
| `trigger-nack` | On the same trigger fixture, use a reviewed bench-only failure that leaves the response and handled tags reachable. Trigger request 7 and check response -7, handled 7, and one attempt for the held request. |
| `implicit-motion` | Import the generated routine and AOI, then configure the Generic Ethernet Module. Verify the baseline with command application disabled. Enable it within the approved scope and confirm that command 6 is acknowledged and read back. |
| `implicit-reconnect` | Interrupt the approved bench connection with a pending command. Restore it, confirm a fresh matched baseline and suspended writes, and reconcile readback before resuming writes. |

Record the controller and communication module catalog numbers and firmware,
route, host OS, release and commit, and exact contract or L5X hashes. For each
case record `pass`, `fail`, `blocked`, or `not-run`, evidence paths, readback,
and restore status. Record Studio 5000 import and re-export separately.
The full [native acceptance checklist](VALIDATION.md#required-nativecontroller-acceptance)
includes connection sizing, watchdog, timing and mode changes.

## Record and review acceptance

Set `$bench` to the local output directory for the run you want to qualify.
Keep the bench receipt, the Motion archive if present, and your evidence in
that directory under `.local/validation/`.

```powershell
$bench = '.local/validation/motion-bench-kit'
./scripts/review-bench.ps1 -BenchDirectory $bench -Initialize
```

Open the generated `hardware-results.json` and fill in the target details.
Mark each Studio 5000 and controller result as `pass`, `fail`, `blocked`,
or `not-run`. For completed attempts, describe the observed behavior and add
paths to the supporting files relative to `$bench`, such as
`evidence/implicit-reconnect.txt`. For controller attempts, also record the
readback or restore outcome, including any unresolved state. Use `observed`
to explain blockers. Initialization leaves existing results intact.

```powershell
./scripts/review-bench.ps1 -BenchDirectory $bench |
  Set-Content -LiteralPath (Join-Path $bench 'hardware-review.md') -Encoding utf8
```

The reviewer checks the results against the original receipt hash and checks
the Motion ZIP if present. The report shows offline, controller, and Studio
5000 results in separate columns or sections. It records the SHA-256 of each
referenced evidence file. Review the observations before accepting a result.
