using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LogixTagRelay;
using LogixTagRelay.Design;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

sealed class BrowserSelfTest(IServer server, IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult()); await started.Task.WaitAsync(stoppingToken);
        // The interface download can spend up to 60 seconds compiling its generated project.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90)); var ct = timeout.Token;
        int count = 0;
        void Check(bool ok, string name) { if (!ok) throw new Exception(name); count++; Console.WriteLine("PASS browser HTTP " + name); }
        try
        {
            using var http = new HttpClient { BaseAddress = new(server.Features.Get<IServerAddressesFeature>()!.Addresses.Single()) };
            string page = await http.GetStringAsync("/", ct);
            Check(page.Contains("explicit-contracts") && page.Contains("implicit-contracts") && page.Contains("project-save-bottom") &&
                page.Contains("back-bottom") && page.Contains("interface-download") && page.Contains("verify-contract") &&
                page.Contains("verify-export"),
                "contract workspace and editor controls are served");
            CheckVerification(Check);
            http.DefaultRequestHeaders.Add("X-LogixTagRelay", "browser");
            const string source = """
                <RSLogix5000Content SoftwareRevision="35.03"><Controller Name="BrowserDemo"><Tags>
                <Tag Name="Double" TagType="Base" DataType="LREAL" ExternalAccess="Read/Write"/>
                <Tag Name="ShortTime" TagType="Base" DataType="TIME32" ExternalAccess="Read/Write"/>
                <Tag Name="Nano" TagType="Base" DataType="LTIME" ExternalAccess="Read/Write"/>
                <Tag Name="NanoDate" TagType="Base" DataType="LDT" ExternalAccess="Read/Write"/>
                <Tag Name="ApiAlive" TagType="Base" DataType="BOOL" ExternalAccess="Read/Write"/>
                <Tag Name="Timer1" TagType="Base" DataType="TIMER" ExternalAccess="Read/Write"/>
                </Tags></Controller></RSLogix5000Content>
                """;
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(source), "file", "demo.L5X");
            using var catalogResponse = await http.PostAsync("api/catalog", form, ct); catalogResponse.EnsureSuccessStatusCode();
            var catalog = JsonSerializer.Deserialize<TagCatalog>(await catalogResponse.Content.ReadAsStringAsync(ct), SyncConfiguration.Json)!;
            Check(catalog.Tags.All(t => t.Selectable), "remaining common types and timer members browse through HTTP");
            var project = new ContractProject("Browser", catalog.Tags.Where(t => t.Name != "ApiAlive").Select(t => new TagSelection(t.Path, Direction.Bidirectional)).ToList(), catalog,
                Namespace: "Browser.Contracts", ClassName: "BrowserTags", Implicit: new(111, 110, 112), Heartbeat: new("ApiAlive"));
            async Task<HttpResponseMessage> Post(string route, string json) => await http.PostAsync(route, new StringContent(json, Encoding.UTF8, "application/json"), ct);
            using var saved = await Post("api/project", project.ToJson());
            Check(saved.IsSuccessStatusCode, "portable project validates and reopens");
            var foreign = new NativeLayoutBaseline(1, "192.0.2.50", project.Route, project.Generate().Configuration.SchemaHash,
                new() { ["Timer1"] = "size 12" });
            var verify = new VerifyContractRequest(JsonSerializer.SerializeToElement(project, SyncConfiguration.Json), foreign);
            using var rejectBaseline = await Post("api/verify-contract", JsonSerializer.Serialize(verify, SyncConfiguration.Json));
            Check(rejectBaseline.StatusCode == HttpStatusCode.BadRequest &&
                (await rejectBaseline.Content.ReadAsStringAsync(ct)).Contains("different contract or PLC route"),
                "contract verification rejects a foreign layout before discovery");
            async Task<HttpResponseMessage> VerifyExport(string xml)
            {
                using var upload = new MultipartFormDataContent();
                upload.Add(new StringContent((project with { Gateway = "" }).ToJson()), "project");
                upload.Add(new StringContent(xml), "file", "comparison.L5X");
                return await http.PostAsync("api/verify-export", upload, ct);
            }
            using var matchingExport = await VerifyExport(source);
            matchingExport.EnsureSuccessStatusCode();
            var exportReport = JsonSerializer.Deserialize<ContractVerificationReport>(await matchingExport.Content.ReadAsStringAsync(ct), SyncConfiguration.Json)!;
            Check(exportReport.Baseline is null && exportReport.Export == new ExportVerificationSource("BrowserDemo", "35.03",
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source))), ExportVerificationStatus.Match) &&
                exportReport.Findings.All(f => f.Unverified),
                "offline verification accepts a matching L5X without a PLC address and records exactly which export was checked");
            var editedExport = System.Xml.Linq.XDocument.Parse(source);
            var tags = editedExport.Descendants("Tag").ToDictionary(t => t.Attribute("Name")!.Value);
            tags["Nano"].Remove();
            tags["ShortTime"].SetAttributeValue("DataType", "DINT");
            tags["Double"].SetAttributeValue("ExternalAccess", "Read Only");
            tags["ApiAlive"].SetAttributeValue("ExternalAccess", "None");
            using var driftExport = await VerifyExport(editedExport.ToString());
            driftExport.EnsureSuccessStatusCode();
            var driftReport = JsonSerializer.Deserialize<ContractVerificationReport>(await driftExport.Content.ReadAsStringAsync(ct), SyncConfiguration.Json)!;
            Check(driftReport.Export?.Status == ExportVerificationStatus.Mismatch &&
                driftReport.Findings.Where(f => !f.Unverified).Select(f => (f.Path, f.Check)).ToHashSet().SetEquals(
                [("Nano", "Symbol"), ("ShortTime", "Type"), ("Double", "External access"), ("ApiAlive", "External access")]),
                "offline verification reports removed tags, changed types and write access for data and heartbeat");
            using var badExport = await VerifyExport("<RSLogix5000Content>");
            Check(badExport.StatusCode == HttpStatusCode.BadRequest, "malformed L5X produces a reviewable error");
            var linked = project with
            {
                Catalog = null, SourceL5x = "demo.L5X",
                SourceSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))
            };
            async Task<HttpResponseMessage> Import(ContractProject linkedProject)
            {
                using var upload = new MultipartFormDataContent();
                upload.Add(new StringContent(linkedProject.ToJson()), "project");
                upload.Add(new StringContent(source), "file", "demo.L5X");
                return await http.PostAsync("api/project", upload, ct);
            }
            using var imported = await Import(linked);
            imported.EnsureSuccessStatusCode();
            using var importedJson = JsonDocument.Parse(await imported.Content.ReadAsStringAsync(ct));
            var portable = ContractProject.FromJson(importedJson.RootElement.GetProperty("project").GetRawText());
            Check(portable.SourceL5x is null && portable.Catalog is not null &&
                portable.Generate().Configuration.SchemaHash == project.Generate().Configuration.SchemaHash,
                "linked project imports with its uploaded L5X and retains its schema");
            using var wrongSource = await Import(linked with { SourceSha256 = new string('0', 64) });
            Check(wrongSource.StatusCode == HttpStatusCode.BadRequest, "linked import enforces the source hash");
            var request = new GenerateRequest(catalog, project.Selections, AssemblyOptions: project.Implicit, Namespace: project.Namespace, ClassName: project.ClassName, Heartbeat: project.Heartbeat);
            using var generated = await Post("api/generate", JsonSerializer.Serialize(request, SyncConfiguration.Json)); generated.EnsureSuccessStatusCode();
            using var zip = new ZipArchive(new MemoryStream(await generated.Content.ReadAsByteArrayAsync(ct)));
            string Read(string name) { using var reader = new StreamReader(zip.GetEntry(name)!.Open()); return reader.ReadToEnd(); }
            var config = SyncConfiguration.FromJson(Read("logixrelay.json"));
            Check(Read("GeneratedTags.cs").Contains("class BrowserTags") && Read("GeneratedTags.cs").Contains("CreateConfiguration") && config.Implicit!.PlcInputAssembly == 111,
                "download preserves C# identity and custom assembly settings");
            Check(ContractProject.FromJson(Read("contract.ltrx.json")).Generate().Configuration.SchemaHash == config.SchemaHash && Read("RelayRoutine.L5X").Contains("ResyncNonce"), "download includes a regenerable project and recovery routine");
            Check(config.Heartbeat is { Tag: "ApiAlive", IntervalMs: 5000 } && config.Fields.All(f => f.Path != "ApiAlive"), "browser retains the five-second explicit heartbeat outside the implicit image");
            using var layout = JsonDocument.Parse(await http.GetStringAsync("api/image-layout", ct));
            var layoutRoot = layout.RootElement;
            int alignment = layoutRoot.GetProperty("alignment").GetInt32();
            int minimumBytes = layoutRoot.GetProperty("headerBytes").GetInt32() + config.Fields.Sum(field =>
                (layoutRoot.GetProperty("scalarBytes").GetProperty(field.Type.ToString()).GetInt32() + alignment - 1) / alignment * alignment);
            Check(minimumBytes == config.PlcToAppBytes && config.AppToPlcBytes == minimumBytes &&
                layoutRoot.GetProperty("maxBytes").GetInt32() == 480 &&
                layoutRoot.GetProperty("stringOverhead").GetInt32() + 17 == PlcTypes.Size(PlcType.STRING, 17), "image sizing metadata matches the generated layout and STRING codec");
            var explicitProject = project with { Name = "Explicit", ClassName = "ExplicitTags", IncludeImplicit = false, Implicit = null, Heartbeat = null };
            const string moduleSource = """
                <RSLogix5000Content SoftwareRevision="35.03" TargetName="Template" TargetType="Module"><Controller Name="Test"><Modules>
                <Module Use="Target" Name="Template" CatalogNumber="ETHERNET-MODULE"><Ports><Port Address="192.0.2.2" /></Ports>
                <Communications PrimCxnInputSize="480" PrimCxnOutputSize="480"><ConfigTag ConfigSize="0"><Data Format="L5K"><![CDATA[[5,112,[0,0]]]]></Data></ConfigTag>
                <Connections><Connection Name="Standard" InputCxnPoint="111" OutputCxnPoint="110" InputSize="480" OutputSize="480">
                <InputTag><Data Format="Decorated"><Structure DataType="AB:ETHERNET_MODULE_SINT_480Bytes:I:0"><ArrayMember Name="Data" DataType="SINT" Dimensions="480" /></Structure></Data></InputTag>
                <OutputTag><Data Format="Decorated"><Structure DataType="AB:ETHERNET_MODULE_SINT_480Bytes:O:0"><ArrayMember Name="Data" DataType="SINT" Dimensions="480" /></Structure></Data></OutputTag>
                </Connection></Connections></Communications></Module></Modules></Controller></RSLogix5000Content>
                """;
            var template = new WorkspaceModuleTemplate("Template.L5X", Convert.ToBase64String(Encoding.UTF8.GetBytes(moduleSource)));
            string Workspace(params ContractProject[] projects) => JsonSerializer.Serialize(new WorkspaceRequest(1, projects.Select(p =>
                new WorkspaceContractRequest(JsonSerializer.SerializeToElement(p, SyncConfiguration.Json), p.IncludeImplicit ? template : null)).ToList()), SyncConfiguration.Json);
            string workspace = Workspace(explicitProject, explicitProject with { Name = "Second explicit", ClassName = "SecondTags" }, project);
            using var workspaceDownload = await Post("api/workspace/generate", workspace);
            if (!workspaceDownload.IsSuccessStatusCode)
                throw new Exception($"Workspace download failed: {await workspaceDownload.Content.ReadAsStringAsync(ct)}");
            using var archive = new ZipArchive(new MemoryStream(await workspaceDownload.Content.ReadAsByteArrayAsync(ct)));
            Check(archive.Entries.Count(e => e.Name == "GeneratedTags.cs") == 3 && archive.Entries.Count(e => e.Name == "logixrelay.json") == 3 &&
                archive.GetEntry("plc/RelayRoutine.L5X") is not null && archive.GetEntry("plc/GenericEthernetModule.L5X") is not null,
                "one interface archive contains every contract, the PLC routine and the attached module import");
            using var compiledBytes = new MemoryStream();
            using (var dll = archive.GetEntry("dist/LogixTagRelay.Contracts.dll")!.Open()) await dll.CopyToAsync(compiledBytes, ct);
            compiledBytes.Position = 0;
            var assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(compiledBytes);
            var compiledType = assembly.GetType("Browser.Contracts.BrowserTags")!;
            var compiledConfig = (SyncConfiguration)compiledType.GetMethod("CreateConfiguration")!.Invoke(null, null)!;
            Check(Activator.CreateInstance(compiledType) is IPlcModel && compiledConfig.SchemaHash == config.SchemaHash &&
                assembly.GetType("Browser.Contracts.ExplicitTags") is not null && assembly.GetType("Browser.Contracts.SecondTags") is not null &&
                archive.GetEntry("dist/LogixTagRelay.Contracts.xml") is not null && archive.GetEntry("Build Contracts.cmd") is not null &&
                archive.GetEntry("LogixTagRelay.Contracts.csproj") is not null && archive.Entries.All(e => !e.Name.EndsWith(".nupkg")),
                "compiled contract DLL loads with all types, matching configuration and rebuild files");
            using var workspaceFile = new StreamReader(archive.GetEntry("LogixTagRelay.workspace.json")!.Open());
            using var reopened = await Post("api/workspace", await workspaceFile.ReadToEndAsync(ct));
            reopened.EnsureSuccessStatusCode();
            using var reopenedJson = JsonDocument.Parse(await reopened.Content.ReadAsStringAsync(ct));
            Check(reopenedJson.RootElement.GetArrayLength() == 3 && reopenedJson.RootElement[2].GetProperty("template").GetProperty("base64").GetString() == template.Base64,
                "the project in the archive reopens all contracts and restores the module attachment");
            using var secondImplicit = await Post("api/workspace/generate", Workspace(project, project));
            Check(secondImplicit.StatusCode == HttpStatusCode.BadRequest, "a workspace rejects a second implicit contract");
            using var duplicateTypes = await Post("api/workspace/generate", Workspace(explicitProject, explicitProject));
            Check(duplicateTypes.StatusCode == HttpStatusCode.BadRequest && (await duplicateTypes.Content.ReadAsStringAsync(ct)).Contains("Browser.Contracts.ExplicitTags"),
                "the interface reports duplicate fully qualified contract types");
            using var bad = await Post("api/project", (project with { Namespace = "namespace" }).ToJson());
            Check(bad.StatusCode == HttpStatusCode.BadRequest, "invalid C# identity is a reviewable validation error");
            using var duplicate = await Post("api/project", project.ToJson().Replace("\"version\": 1", "\"version\": 1, \"version\": 1"));
            Check(duplicate.StatusCode == HttpStatusCode.BadRequest, "duplicate project JSON keys are rejected");
            using var large = await Post("api/generate", JsonSerializer.Serialize(request with { AssemblyBytes = 484 }, SyncConfiguration.Json));
            Check(large.StatusCode == HttpStatusCode.BadRequest, "browser never emits oversized implicit images");
            Console.WriteLine($"{count} browser HTTP checks passed.");
        }
        catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
        finally { lifetime.StopApplication(); }
    }

    private static void CheckVerification(Action<bool, string> check)
    {
        var first = new TagNode("First", "Motor.First", "DINT", "Read/Write", []);
        var second = new TagNode("Second", "Motor.Second", "DINT", "Read/Write", []);
        var motor = new TagNode("Motor", "Motor", "MotorData", "Read/Write", [first, second]);
        var recipe = new TagNode("Recipe", "Recipe", "RecipeText", "Read/Write", [], StringCapacity: 12);
        var samples = new TagNode("Samples", "Samples", "DINT", "Read Only",
            [new("[0]", "Samples[0]", "DINT", "Read Only", [])], true, Dimensions: [1]);
        var catalog = new TagCatalog("Bench", "35.03", [motor, recipe, samples]);
        var project = new ContractProject("Layout", [new("Motor", Direction.Bidirectional), new("Recipe", Direction.PlcToApp),
            new("Samples[0]", Direction.PlcToApp)], catalog, IncludeImplicit: false);
        var config = project.Generate().Configuration;
        var original = motor with
        {
            NativeLayout = "size 8",
            Children = [first with { NativeLayout = "offset 0" }, second with { NativeLayout = "offset 4" }]
        };
        var old = ContractVerification.Compare(config, catalog, catalog with { Tags = [original, recipe, samples] }, null);
        check(old.Baseline is not null && old.Findings.Any(f => f.Check == "Native layout" && f.Unverified),
            "initial verification collects layout while treating the missing baseline as unverified");
        var compatible = ContractVerification.Compare(config, catalog, catalog with { Tags = [original, recipe, samples] }, old.Baseline);
        check(compatible.Findings.All(f => f.Unverified) && compatible.Findings.All(f => f.Check != "Native layout"),
            "unchanged metadata matches the known layout and keeps permissions unverified");
        var moved = original with { Children = [first with { NativeLayout = "offset 4" }, second with { NativeLayout = "offset 0" }] };
        var changed = ContractVerification.Compare(config, catalog,
            catalog with { Tags = [moved, recipe with { StringCapacity = 20 }, samples with { Dimensions = [2] }] }, old.Baseline);
        check(changed.Baseline is null && changed.Findings.Count(f => !f.Unverified && f.Check == "Native layout") == 2 &&
            changed.Findings.Any(f => f.Check == "STRING capacity" && !f.Unverified) &&
            changed.Findings.Any(f => f.Check == "Array shape" && !f.Unverified),
            "verification detects same-size native UDT relocation, STRING capacity and array shape drift");
        var unavailable = ContractVerification.Compare(config, catalog,
            catalog with { Tags = [original with { Children = [], UnsupportedReason = "Template unavailable" }, recipe, samples] }, old.Baseline);
        check(unavailable.Baseline is null && unavailable.Findings.All(f => f.Unverified) &&
            unavailable.Findings.Any(f => f.Path == "Motor" && f.Check == "Metadata"),
            "unavailable template metadata does not masquerade as member removal or a fresh layout baseline");
        var export = ContractVerification.CompareExport(config, catalog, catalog with
        {
            Tags = [motor, recipe with { StringCapacity = 20, Access = "Read Only" }, samples with { Dimensions = [2] }]
        }, project.Selections, new string('A', 64));
        check(export.Findings.Where(f => !f.Unverified).Select(f => (f.Path, f.Check)).ToHashSet().SetEquals(
            [("Recipe", "STRING capacity"), ("Samples", "Array shape")]),
            "offline verification catches STRING and array drift and accepts reduced permissions for a read-only selection");
        var serviceMode = new TagNode("ServiceMode", "Motor.ServiceMode", "BOOL", "Read Only", []);
        var revised = catalog with { Tags = [motor with { Children = [second, first, serviceMode] }, recipe, samples] };
        var changedMembers = ContractVerification.CompareExport(config, catalog, revised, project.Selections, new string('C', 64));
        check(changedMembers.Export?.Status == ExportVerificationStatus.Mismatch &&
            changedMembers.Findings.Where(f => !f.Unverified).Select(f => (f.Path, f.Check)).ToHashSet().SetEquals(
                [("Motor.ServiceMode", "Added UDT member"), ("Motor", "UDT member order")]),
            "offline verification detects additions and relative member order changes for a whole UDT");
        var single = project with { Selections = [new("Motor.First", Direction.Bidirectional)] };
        var unaffectedLeaf = ContractVerification.CompareExport(single.Generate().Configuration, catalog, revised, single.Selections,
            new string('C', 64));
        check(unaffectedLeaf.Export?.Status == ExportVerificationStatus.Match,
            "offline verification ignores changes to unselected siblings of an individually selected member");
        var controls = new[]
        {
            new TagNode("Trigger", "Trigger", "DINT", "Read Only", []),
            new TagNode("Handled", "Handled", "DINT", "Read/Write", []),
            new TagNode("Response", "Response", "DINT", "Read/Write", [])
        };
        var triggerCatalog = catalog with { Tags = [..catalog.Tags, ..controls] };
        var triggered = (project with
        {
            Catalog = triggerCatalog,
            Explicit = new(TriggerTag: "Trigger", HandledTriggerTag: "Handled", ResponseTag: "Response")
        }).Generate().Configuration;
        var lockedReply = ContractVerification.CompareExport(triggered, triggerCatalog, triggerCatalog with
        {
            Tags = [..catalog.Tags, controls[0], controls[1] with { Access = "Read Only" }, controls[2] with { Access = "Read Only" }]
        }, project.Selections, new string('B', 64));
        check(lockedReply.Findings.Where(f => !f.Unverified).Select(f => (f.Path, f.Check)).ToHashSet().SetEquals(
            [("Handled", "External access"), ("Response", "External access")]),
            "offline verification requires writable trigger replies and accepts a read-only trigger");
    }
}
