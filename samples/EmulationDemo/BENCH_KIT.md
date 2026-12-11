# Motion bench kit

Use the kit with a dedicated bench PLC or the LogixTagRelay Emulator. The
checkout's bench receipt records the run and the hashes of this archive and its
contents.

## Prepare the PLC fixture

1. Open `Motion.L5X` to review the tag declarations. This small catalog fixture
   describes the controller-scoped `Motion` UDT instance and three DINT trigger
   tags. Create the matching declarations in your bench project and check their
   external access. Arrange bench logic or manual input for `Motion.ActualPosition`,
   `Motion.InPosition`, and `Motion.Speed`.
2. For timed explicit I/O, use `logixrelay.json`. For DINT-triggered explicit I/O,
   use `logixrelay-triggered.json`. Set the gateway and route for the bench PLC.
   Use the bundled `GeneratedTags.g.cs` as the model for either config.
3. For implicit I/O, use `logixrelay.json` and configure a Generic Ethernet
   Module named `LogixRelay` using `ModuleSetup.txt`. It points to the PC NIC
   running the adapter. The input and output each use 40 SINTs. Import
   `RelayRoutine.L5X` into the intended bench program and schedule
   `LogixRelay_PS_Sync`. The routine embeds the merge AOI. The standalone
   `LTR_SintMerge.L5X` and `LTR_SintMerge.st` are available for separate review.
4. Verify and re-export the native routine after import. Start the implicit test
   with `LogixRelay_PS_ApplyCommands` false and record the baseline before
   authorizing writes.

## Run the emulator

Load the selected JSON config in the Emulator, set `Motion.Speed` above zero,
and run `motion.js`. The script updates actual position and in-position after
a command. With the triggered config, it also advances the request sequence
after the prior request is handled.

Use the [bench case list](https://github.com/votecoffee/LogixTagRelay/blob/main/docs/BENCH_VALIDATION.md#run-the-corresponding-controller-cases)
and record Studio 5000 and controller outcomes separately.
