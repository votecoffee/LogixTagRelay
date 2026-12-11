using System.Text.Json.Serialization;

namespace LogixTagRelay.Design;

internal sealed record NativeLayoutBaseline(int Version, string Gateway, string Route, string SchemaHash, Dictionary<string, string> Layout);
internal sealed record VerificationFinding(string Path, string Check, string Expected, string Observed, bool Unverified = false);
internal enum ExportVerificationStatus { Match, Mismatch, Incomplete }
internal sealed record ExportVerificationSource(string Controller, string SoftwareRevision, string Sha256, ExportVerificationStatus Status);
internal sealed record ContractVerificationReport(int PathsChecked, List<VerificationFinding> Findings, NativeLayoutBaseline? Baseline)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ExportVerificationSource? Export { get; init; }
}

internal static class ContractVerification
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    internal static string[] RequestedPaths(SyncConfiguration config) =>
        config.Fields.Select(f => f.Path).Concat(
            new[] { config.Explicit?.TriggerTag, config.Explicit?.MirrorTag, config.Explicit?.ResponseTag, config.Heartbeat?.Tag }
            .OfType<string>()).Distinct(Paths).ToArray();

    internal static void ValidateBaseline(SyncConfiguration config, NativeLayoutBaseline? baseline)
    {
        if (baseline is null) return;
        if (baseline.Version != 1 || baseline.Layout is not { Count: > 0 and <= 20000 } ||
            baseline.Layout.Keys.Distinct(Paths).Count() != baseline.Layout.Count ||
            baseline.Layout.Values.Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 120))
            throw new ArgumentException("Choose a valid version 1 native layout baseline.");
        if (!Paths.Equals(baseline.Gateway, config.Gateway) || !Paths.Equals(baseline.Route, config.Route) ||
            !Paths.Equals(baseline.SchemaHash, config.SchemaHash))
            throw new ArgumentException("The native layout baseline belongs to a different contract or PLC route.");
    }

    internal static ContractVerificationReport Compare(SyncConfiguration config, TagCatalog expected, TagCatalog live,
        NativeLayoutBaseline? baseline) => Compare(config, expected, live, baseline, null);

    internal static ContractVerificationReport CompareExport(SyncConfiguration config, TagCatalog expected, TagCatalog exported,
        IReadOnlyList<TagSelection> selections, string sha256)
    {
        var report = Compare(config, expected, exported, null, selections.Select(selection => selection.Path).ToHashSet(Paths));
        var status = report.Findings.Any(f => !f.Unverified) ? ExportVerificationStatus.Mismatch
            : report.Findings.Count > 0 ? ExportVerificationStatus.Incomplete : ExportVerificationStatus.Match;
        report.Findings.Add(new("$contract", "Live metadata", "Controller layout and permissions",
            "L5X describes the saved project. Use the live check for native layout.", Unverified: true));
        return report with { Export = new(exported.Controller, exported.SoftwareRevision, sha256, status) };
    }

    private static ContractVerificationReport Compare(SyncConfiguration config, TagCatalog expected, TagCatalog actual,
        NativeLayoutBaseline? baseline, HashSet<string>? exportSelections)
    {
        ValidateBaseline(config, baseline);
        bool offline = exportSelections is not null;
        var requested = RequestedPaths(config);
        var requestedPaths = requested.ToHashSet(Paths);
        var writable = !offline ? null : config.Fields.Where(f => f.CanWrite).Select(f => f.Path)
            .Concat(new[] { config.Explicit?.MirrorTag, config.Explicit?.ResponseTag, config.Heartbeat?.Tag }.OfType<string>()).ToHashSet(Paths);
        var relevant = requested.Concat(requested.SelectMany(Ancestors)).ToHashSet(Paths);
        var priorLayout = baseline is null ? null : new Dictionary<string, string>(baseline.Layout, Paths);
        var saved = Flatten(expected.Tags).Where(n => relevant.Contains(n.Path)).ToArray();
        var savedPaths = saved.Select(n => n.Path).ToHashSet(Paths);
        var observations = Flatten(actual.Tags).Where(n => relevant.Contains(n.Path)).ToDictionary(n => n.Path, Paths);
        var layout = new Dictionary<string, string>(Paths);
        var findings = new List<VerificationFinding>();
        var unknown = new HashSet<string>(Paths);
        foreach (string path in requested.Where(path => !savedPaths.Contains(path)))
            findings.Add(new(path, "Saved catalog", "Mapped tag metadata", "Missing from saved catalog", Unverified: true));
        foreach (var node in saved)
        {
            if (Ancestors(node.Path).Any(unknown.Contains)) continue;
            if (!observations.TryGetValue(node.Path, out var observed))
            {
                findings.Add(new(node.Path, "Symbol", node.DataType, offline ? "Missing from L5X export" : "Missing from controller discovery"));
                unknown.Add(node.Path);
                continue;
            }
            if (observed.UnsupportedReason is { } reason && (!offline || reason != "ExternalAccess=None"))
            {
                findings.Add(new(node.Path, "Metadata", node.DataType, reason, Unverified: true));
                unknown.Add(node.Path);
                continue;
            }
            if (writable is not null && requestedPaths.Contains(node.Path))
            {
                bool needsWrite = writable.Contains(node.Path);
                if (observed.Access != "Read/Write" && (needsWrite || observed.Access != "Read Only"))
                    findings.Add(new(node.Path, "External access", needsWrite ? "Read/Write" : "Read access", observed.Access));
            }
            string expectedType = node.AtomicType?.ToString() ?? node.DataType;
            string observedType = observed.AtomicType?.ToString() ?? observed.DataType;
            bool sameType = Paths.Equals(expectedType, observedType);
            if (!sameType)
                findings.Add(new(node.Path, "Type", expectedType, observedType));
            if (node.IsArray != observed.IsArray || node.IsArray && !node.ArrayDimensions.SequenceEqual(observed.ArrayDimensions))
                findings.Add(new(node.Path, "Array shape", Shape(node), Shape(observed)));
            if (node.StringCapacity != observed.StringCapacity)
                findings.Add(new(node.Path, "STRING capacity", node.StringCapacity.ToString(), observed.StringCapacity.ToString()));
            if (exportSelections is not null && sameType && !node.IsArray && !observed.IsArray && node.Children.Count > 0 &&
                (exportSelections.Contains(node.Path) || Ancestors(node.Path).Any(exportSelections.Contains)))
                CompareMembers(node, observed, findings);
            if (observed.NativeLayout is not null) layout.Add(node.Path, observed.NativeLayout);
            if (priorLayout?.TryGetValue(node.Path, out var previous) == true &&
                !string.Equals(previous, observed.NativeLayout, StringComparison.Ordinal))
                findings.Add(new(node.Path, "Native layout", previous, observed.NativeLayout ?? "Unavailable", observed.NativeLayout is null));
        }

        if (offline) return new(requested.Length, findings, null);

        if (layout.Count > 0 && priorLayout is null)
            findings.Add(new("$contract", "Native layout", "Known-good controller layout", "No baseline supplied", Unverified: true));
        else if (priorLayout is not null)
            foreach (var entry in layout.Where(entry => !priorLayout.ContainsKey(entry.Key)))
                findings.Add(new(entry.Key, "Native layout", "Known-good controller layout", "Missing from baseline", Unverified: true));
        findings.Add(new("$contract", "External access", "Current controller permissions", "Symbol discovery does not verify live tag access permissions", Unverified: true));
        bool incompleteLayout = priorLayout?.Keys.Any(path => relevant.Contains(path) && !layout.ContainsKey(path)) == true;
        var captured = layout.Count > 0 && unknown.Count == 0 && !incompleteLayout &&
            requested.All(savedPaths.Contains) && findings.All(f => f.Unverified)
            ? new NativeLayoutBaseline(1, config.Gateway, config.Route, config.SchemaHash, layout)
            : null;
        return new(requested.Length, findings, captured);
    }

    private static void CompareMembers(TagNode expected, TagNode observed, List<VerificationFinding> findings)
    {
        var savedPaths = expected.Children.Select(child => child.Path).ToHashSet(Paths);
        var actualPaths = observed.Children.Select(child => child.Path).ToHashSet(Paths);
        foreach (var child in observed.Children.Where(child => !savedPaths.Contains(child.Path)))
            findings.Add(new(child.Path, "Added UDT member", "Absent from the saved selection", child.DataType));

        // Added and removed children have separate findings. Compare the relative order of common members.
        var savedOrder = expected.Children.Select(child => child.Path).Where(actualPaths.Contains).ToArray();
        var actualOrder = observed.Children.Select(child => child.Path).Where(savedPaths.Contains).ToArray();
        if (!savedOrder.SequenceEqual(actualOrder, Paths))
            findings.Add(new(expected.Path, "UDT member order", string.Join(", ", savedOrder), string.Join(", ", actualOrder)));
    }

    private static IEnumerable<string> Ancestors(string path)
    {
        for (int i = 0; i < path.Length; i++)
            if (path[i] is '.' or '[') yield return path[..i];
    }

    private static IEnumerable<TagNode> Flatten(IEnumerable<TagNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children)) yield return child;
        }
    }

    private static string Shape(TagNode node) => node.IsArray ? "[" + string.Join(",", node.ArrayDimensions) + "]" : "Scalar";
}
