param([string]$OutputDirectory, [string]$PackageDirectory)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo 'artifacts/windows' }
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$version = ([xml](Get-Content -Raw -LiteralPath (Join-Path $repo 'Directory.Build.props'))).Project.PropertyGroup.Version
$name = "LogixTagRelay-$version-win-x64.zip"
$zip = Join-Path $OutputDirectory $name
if (Test-Path -LiteralPath $zip) { throw "$zip already exists. Specify a new output directory for a fresh build." }
$feedZip = Join-Path $OutputDirectory "LogixTagRelay-$version-local-nuget.zip"
$packages = @()
if ($PackageDirectory) {
    if (Test-Path -LiteralPath $feedZip) { throw "$feedZip already exists. Specify a new output directory for a fresh build." }
    $ids = @('LogixTagRelay','LogixTagRelay.Build','LogixTagRelay.Design','LogixTagRelay.Emulation','LogixTagRelay.Logix','LogixTagRelay.Opener')
    $packages = foreach ($id in $ids) {
        $library = Join-Path $PackageDirectory "$id.$version.nupkg"
        if (!(Test-Path -LiteralPath $library -PathType Leaf)) { throw "Missing $library. Run release verification first." }
        Get-Item -LiteralPath $library
        $symbols = Join-Path $PackageDirectory "$id.$version.snupkg"
        if (Test-Path -LiteralPath $symbols -PathType Leaf) { Get-Item -LiteralPath $symbols }
    }
}

$build = Join-Path $OutputDirectory ('build-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $build 'release'
$notices = Join-Path $stage 'licenses'
New-Item -ItemType Directory -Force -Path $notices | Out-Null

$programs = @(
    @{ Project = 'tools/LogixTagRelay.Browser'; AppHost = 'LogixTagRelay.Browser'; Name = 'LogixTagRelay.ContractEditor' }
    @{ Project = 'tools/LogixTagRelay.Emulator'; AppHost = 'LogixTagRelay.Emulator'; Name = 'LogixTagRelay.Emulator' }
    @{ Project = 'samples/EmulationDemo'; AppHost = 'EmulationDemo'; Name = 'LogixTagRelay.MotionDemo' }
)
$publishOptions = @('--configuration','Release','--runtime','win-x64','--self-contained','true',
    '--nologo','-v','quiet','-p:PublishSingleFile=true','-p:IncludeAllContentForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true','-p:DebugType=embedded','-p:ContinuousIntegrationBuild=true')
foreach ($program in $programs) {
    $project = Join-Path $repo $program.Project
    $publish = Join-Path $build $program.Name
    & dotnet publish $project @publishOptions --output $publish
    if ($LASTEXITCODE) { throw "Publish failed for $($program.Project)." }
    Copy-Item -LiteralPath (Join-Path $publish "$($program.AppHost).exe") -Destination (Join-Path $stage "$($program.Name).exe")
}

Copy-Item -LiteralPath (Join-Path $repo 'LICENSE'),(Join-Path $repo 'THIRD_PARTY_NOTICES.md') -Destination $stage
Copy-Item -Path (Join-Path $repo 'licenses/*.txt') -Destination $notices
Copy-Item -LiteralPath (Join-Path $repo 'samples/EmulationDemo/Motion.L5X') -Destination $stage

$browserAssets = Get-Content -Raw -LiteralPath (Join-Path $repo 'tools/LogixTagRelay.Browser/obj/project.assets.json') | ConvertFrom-Json
$framework = $browserAssets.project.frameworks.'net8.0'
$runtimeNames = @('Microsoft.NETCore.App.Runtime.win-x64','Microsoft.AspNetCore.App.Runtime.win-x64')
foreach ($runtime in $runtimeNames) {
    $download = $framework.downloadDependencies | Where-Object name -EQ $runtime
    $packVersion = $download.version.TrimStart('[').Split(',')[0].TrimEnd(']')
    $package = $browserAssets.packageFolders.PSObject.Properties.Name |
        ForEach-Object { Join-Path $_ "$($runtime.ToLowerInvariant())/$packVersion" } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
    if (!$package) { throw "Cannot find runtime package $runtime $packVersion to include its notices." }
    Copy-Item -LiteralPath (Join-Path $package 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $notices "$runtime.NOTICES.txt")
    $license = Join-Path $package 'LICENSE.TXT'
    if (Test-Path -LiteralPath $license -PathType Leaf) {
        Copy-Item -LiteralPath $license -Destination (Join-Path $notices "$runtime.LICENSE.txt")
    } else {
        $metadata = [xml](Get-Content -Raw -LiteralPath (Join-Path $package "$($runtime.ToLowerInvariant()).nuspec"))
        $commit = $metadata.package.metadata.repository.commit
        Invoke-WebRequest -Uri "https://raw.githubusercontent.com/dotnet/aspnetcore/$commit/LICENSE.txt" -OutFile (Join-Path $notices "$runtime.LICENSE.txt")
    }
}

$managedSource = '343d1b0edeb7fcbae5d56e81477af7b3dc5b05fa'
$nativeImportSource = '6ba1b192553372e65fb10eb6a0f1fb577890bdb9'
Invoke-WebRequest -Uri "https://raw.githubusercontent.com/libplctag/libplctag.NET/$managedSource/LICENSE" -OutFile (Join-Path $notices 'libplctag.MPL-2.0.txt')
@"
libplctag 1.5.2 and libplctag.NativeImport 1.0.41 are distributed under MPL-2.0.
Their corresponding source, including the native source linked by the upstream build, is available from:

https://github.com/libplctag/libplctag.NET/tree/$managedSource
https://github.com/libplctag/libplctag.NET/tree/$nativeImportSource
"@ | Set-Content -LiteralPath (Join-Path $notices 'libplctag.SOURCE.txt') -Encoding utf8

@"
LogixTagRelay $version for Windows x64

Extract this ZIP before running the programs. Each executable includes its .NET runtime.
The executable files are unsigned previews. Verify the ZIP against its published SHA-256.

Contract Editor
  Run LogixTagRelay.ContractEditor.exe and open http://127.0.0.1:5274.
  Add a contract and load Motion.L5X to try selecting tags without a controller.
  Expand Verify contract and use Compare L5X export for an offline comparison.
  Verify contract against PLC compares the selection with read-only controller metadata.
  Use a known-good observed layout JSON to compare native UDT offsets.
  Download interface requires a .NET SDK with .NET 8 targeting support to compile the DLL.
  To reference the result in Visual Studio, use the matching local NuGet ZIP from the release.

PLC emulator and motion demo
  Run LogixTagRelay.Emulator.exe and open http://127.0.0.1:5275.
  Leave the built-in motion example loaded and click Run script.
  Run LogixTagRelay.MotionDemo.exe from PowerShell to send a position command:
    .\LogixTagRelay.MotionDemo.exe explicit 25
    .\LogixTagRelay.MotionDemo.exe implicit 50
  Both runs use only the localhost emulator. Keep each server console open while in use.

https://github.com/votecoffee/LogixTagRelay
"@ | Set-Content -LiteralPath (Join-Path $stage 'START HERE.txt') -Encoding utf8

Add-Type -AssemblyName System.IO.Compression.FileSystem
function Write-ReleaseArchive([string]$Source, [string]$Destination) {
    [IO.Compression.ZipFile]::CreateFromDirectory($Source, $Destination, [IO.Compression.CompressionLevel]::NoCompression, $false)
    $hash = (Get-FileHash -LiteralPath $Destination -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($Destination))" | Set-Content -LiteralPath "$Destination.sha256" -Encoding ascii
    Write-Output "Built $Destination"
    Write-Output "SHA-256 $hash"
}

Write-ReleaseArchive $stage $zip
if ($PackageDirectory) {
    $feed = Join-Path $build 'local-nuget'
    New-Item -ItemType Directory -Path $feed | Out-Null
    foreach ($package in $packages) { Copy-Item -LiteralPath $package.FullName -Destination $feed }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install Local NuGet Feed.cmd'),(Join-Path $PSScriptRoot 'Install-LocalNuGetFeed.ps1') -Destination $feed
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE'),(Join-Path $repo 'THIRD_PARTY_NOTICES.md') -Destination $feed
    @"
LogixTagRelay $version local NuGet feed

Extract the ZIP to a folder. In Visual Studio, add that folder under Tools > Options >
NuGet Package Manager > Package Sources. Use Manage NuGet Packages with prereleases
enabled to install the packages for your project. Keep nuget.org or your approved
dependency source enabled for third-party packages.

Install Local NuGet Feed.cmd optionally copies the .nupkg files to your reusable
LogixTagRelay feed under LocalAppData and prints the path to register.

https://github.com/votecoffee/LogixTagRelay/blob/main/docs/LOCAL_NUGET_FEED.md
"@ | Set-Content -LiteralPath (Join-Path $feed 'START HERE.txt') -Encoding utf8
    Write-ReleaseArchive $feed $feedZip
}
