# Contract projects

## Compare with an L5X export

Open a contract in the Contract Editor and expand **Verify contract**. Choose
an updated controller L5X under **L5X export to compare**, then select
**Compare L5X export**. This checks the mapped tags and controls for missing
paths, type changes, array dimensions, STRING capacity, and insufficient
declared external access. Whole-UDT selections also report added members and
changes in declaration order, including inside nested UDTs and arrays. An
individual member selection is checked independently of its unselected siblings.
Use an export that contains the mapped programs, tags, and UDT definitions.
The downloaded report identifies the export by controller name, software
revision, and SHA-256.

The comparison reads the selected file locally. It leaves the contract's
catalog in place. Live layout and permissions still require controller checks.

### Verify an export from the command line

Run the same comparison from the source checkout.

```powershell
dotnet run --project src/LogixTagRelay.Build -c Release -- verify-export path/to/contract.ltrx.json path/to/controller.l5x
```

From an installed `LogixTagRelay.Build` package, run `dotnet` with
`tools/net8.0/any/LogixTagRelay.Build.dll` from the package directory and the
same `verify-export` arguments. The project can embed a catalog or reference
a source L5X. Relative references resolve beside the project file and any
pinned SHA-256 must match.

A completed comparison writes JSON to standard output, including the candidate
export hash and `export.status`. Use the exit code to gate a script.

| Exit code | Export status | Meaning |
| --- | --- | --- |
| 0 | `Match` | All mapped metadata checks supported by the L5X passed. |
| 2 | `Mismatch` | The export contains at least one confirmed contract difference. |
| 3 | `Incomplete` | Required metadata was unavailable, with zero confirmed differences. |
| 1 | | An input or command failed. See the diagnostic on standard error. |

## Verify against the PLC

Open a contract in the Contract Editor and fill in its PLC address and CIP
route. Expand **Verify contract** and select **Verify contract against PLC**.
The read-only check compares selected tag paths and controls with the
controller's current symbol and template metadata. The report covers missing
tags, type changes, array shape, and STRING capacity, and identifies metadata
the check could not verify.

Use **Download observed layout** from a known-good controller. Supply that
JSON on a later check to compare native UDT sizes, member offsets, and packed
BOOL positions. An L5X export describes the tag structure and permissions.
Exact controller offsets come from the live layout baseline. Keep reports
and baselines with plant addresses under ignored `.local/validation/`.

The check leaves saved projects and write settings untouched. Confirm live
write permissions separately before enabling writes.

For a complete walkthrough from the ZIP to a working .NET app, see the
[consumer manual](CONSUMER_MANUAL.md).

Use the browser's contract list to add, edit, and delete explicit contracts and
one implicit contract. **Save contract** validates the contract and stores it in the
current browser. **Export project** downloads one `.workspace.json` containing every
saved contract and its module attachment, if present. **Download interface** creates
one ZIP with that workspace file, a compiled DLL and IntelliSense XML in `dist/`,
and the editable `.ltrx.json`, generated C# and configuration under `contracts/`.
The PLC artifacts for an implicit contract are in `plc/`. `Build Contracts.cmd`
recompiles the included C# using the core package from your configured NuGet source.

**Open or import** opens a `.workspace.json` as the current project, with confirmation
before replacing existing entries. It can also import a single `.ltrx.json` into the
current project. For a contract that references `sourceL5x`, choose the companion
L5X export when prompted. The browser verifies an optional `sourceSha256` pin and
stores an embedded catalog. Refresh the catalog when controller definitions change.

In the implicit editor, the optional Generic Ethernet Module export supplies the
native module definition for the generated module import. The selected catalog
tags and UDT members determine the minimum SINT image size in each direction.
Leave the override blank to use that size automatically, or enter a larger aligned
size up to 480 bytes. An attached module template is resized to the generated image.
Explicit contracts address tags by name. Each contract may have a separate optional
BOOL heartbeat that uses explicit messaging and defaults to five seconds.

To regenerate from `.ltrx.json` in your own build, use a dedicated class library
with these package references. [Local preview feed setup](LOCAL_NUGET_FEED.md)

```xml
<ItemGroup>
  <PackageReference Include="LogixTagRelay" Version="0.8.2-preview.2" />
  <PackageReference Include="LogixTagRelay.Build" Version="0.8.2-preview.2" PrivateAssets="all" />
  <LogixContract Include="telemetry.ltrx.json" />
</ItemGroup>
```

Normal `dotnet build` generates source under `obj/.../LogixTagRelay`, compiles it into
the class library, and copies JSON to `contracts/<project-file-stem>/logixrelay.json`
under its output directory and propagates it to referencing applications. The generated
class also exposes `CreateConfiguration()` with its embedded matching configuration.
Consumers reference that library for ordinary compiler
checking and IntelliSense. Do not also compile a downloaded manual GeneratedTags.cs.
Use distinct file stems and namespaces for multiple contract projects in one library.

Project validation errors appear as `LTR001` MSBuild diagnostics. Type checking of the
generated API uses the ordinary C# compiler. Generation does not browse or write a PLC.
Outputs are only rewritten when their text changes; referenced L5X files are read on
every generation, so changed sources are not hidden by stale incremental timestamps.

The standalone generator also supports:

```powershell
dotnet run --project src/LogixTagRelay.Build -- generate path/to/contract.ltrx.json path/to/output
dotnet run --project src/LogixTagRelay.Build -- compare old/logixrelay.json new/logixrelay.json
```

Comparison reports member removals, additions, changed types/access/layout, image
lengths and assembly settings. Additions still change the wire schema: regenerate both
PLC and API peers together. Runtime model/config matching remains mandatory.

`samples/ContractProjectDemo` demonstrates source-bound build generation from this repo.

## IntelliSense descriptions

Generated XML summaries use exported tag descriptions and operand comments, then
UDT member defaults or the UDT type description where applicable. Multiline text
is retained as XML documentation paragraphs and escaped safely. Program-scoped,
nested and indexed operand comments are preserved in saved catalogs. Exports with
localized documentation use CurrentLanguage, or en-US when unspecified.

If several instances share one generated UDT type but have different member
comments, IntelliSense remarks list the descriptions with their PLC paths. Array
element overrides are listed similarly. This preserves the generated CLR type
identity and rectangular array element type. Missing comments retain path/type
fallback summaries. Description edits do not change the wire schema.

The current live CIP browser does not retrieve documentation; load an L5X export
containing comments to include them. See [release verification](RELEASING.md) for
compiled XML documentation and package-consumer checks.
