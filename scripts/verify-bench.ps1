param(
  [switch]$NoBuild,
  [switch]$ExportMotionKit,
  [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) {
  $OutputDirectory = Join-Path $root ('.local/validation/bench-' + [DateTimeOffset]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'))
}
New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$output = (Resolve-Path -LiteralPath $OutputDirectory).Path
Push-Location $root
try {
  $manifestPath = 'docs/bench-validation.json'
  $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
  $hashes = [ordered]@{}
  $files = @($manifestPath) + @($manifest.cases.fixture) + @($manifest.cases.contract)
  if ($ExportMotionKit) {
    $motionRoot = 'samples/EmulationDemo'
    $kitSourceFiles = @('motion.js', 'BENCH_KIT.md')
    $files += @($kitSourceFiles | ForEach-Object { "$motionRoot/$_" })
    $kitDirectory = Join-Path $output 'motion-kit'
  }
  foreach ($file in ($files | Where-Object { $_ } | Sort-Object -Unique)) {
    $hashes[$file] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
  }

  $suites = @(
    @{ name = 'offline'; project = 'tests/LogixTagRelay.Tests'; arguments = @() },
    @{ name = 'emulator'; project = 'tools/LogixTagRelay.Emulator'; arguments = @('--', '--self-test', 'true') }
  )
  if ($ExportMotionKit) { $suites[0].arguments = @('--', '--generate-emulation', $kitDirectory) }
  $results = foreach ($suite in $suites) {
    $arguments = @('run', '--project', $suite.project, '-c', 'Release')
    if ($NoBuild) { $arguments += '--no-build' }
    $arguments += @($suite.arguments)
    $log = Join-Path $output ($suite.name + '.log')
    $lines = & dotnet @arguments 2>&1
    $exitCode = $LASTEXITCODE
    $lines | Out-File -LiteralPath $log -Encoding utf8
    foreach ($item in ($manifest.cases | Where-Object suite -EQ $suite.name)) {
      $marker = "[bench:$($item.id)]"
      $passed = @($lines | Where-Object { "$_".StartsWith('PASS ') -and "$_".EndsWith($marker) }).Count -eq 1
      [ordered]@{
        id = $item.id
        suite = $suite.name
        result = $(if ($passed) { 'pass' } elseif ($exitCode -eq 0) { 'missing' } else { 'not-proven' })
        suiteExitCode = $exitCode
        suiteLog = [IO.Path]::GetFileName($log)
        controller = 'not-run'
        studio5000 = 'not-run'
      }
    }
  }
  $receipt = [ordered]@{
    manifestVersion = $manifest.version
    commit = git rev-parse HEAD
    workingTreeDirty = @(git status --porcelain).Count -gt 0
    reusedReleaseBuild = $NoBuild.IsPresent
    completedUtc = [DateTimeOffset]::UtcNow.ToString('O')
    sourceSha256 = $hashes
    results = @($results)
  }
  $receiptPath = Join-Path $output 'bench-receipt.json'
  $receipt | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $receiptPath -Encoding utf8
  Write-Output "Bench receipt and logs: $output"
  if (@($results).Count -ne $manifest.cases.Count -or @($results | Where-Object { $_.result -ne 'pass' -or $_.suiteExitCode -ne 0 }).Count) {
    throw 'Bench validation failed. See the receipt and suite logs.'
  }

  if ($ExportMotionKit) {
    $fixture = Get-FileHash -LiteralPath (Join-Path $kitDirectory 'Motion.L5X') -Algorithm SHA256
    if ($fixture.Hash -ne $hashes["$motionRoot/Motion.L5X"]) {
      throw 'The generated Motion kit used a different catalog fixture. Rebuild and run again.'
    }
    foreach ($name in 'logixrelay.json', 'logixrelay-triggered.json') {
      $reference = (Get-Content -LiteralPath "$motionRoot/$name" -Raw).Replace("`r`n", "`n").TrimEnd()
      $generated = (Get-Content -LiteralPath (Join-Path $kitDirectory $name) -Raw).Replace("`r`n", "`n").TrimEnd()
      if ($generated -cne $reference) {
        throw "Generated $name differs from the Motion bench fixture. Reconcile the configs before using the kit."
      }
    }
    foreach ($name in $kitSourceFiles) {
      Copy-Item -LiteralPath "$motionRoot/$name" -Destination $kitDirectory
      $copied = Get-FileHash -LiteralPath (Join-Path $kitDirectory $name) -Algorithm SHA256
      if ($copied.Hash -ne $hashes["$motionRoot/$name"]) {
        throw "Motion kit source $name changed during validation. Run again."
      }
    }
    $kitHashes = [ordered]@{}
    $kitNames = @('Motion.L5X', 'GeneratedTags.g.cs', 'logixrelay.json', 'logixrelay-triggered.json',
      'RelayRoutine.L5X', 'LTR_SintMerge.L5X', 'LTR_SintMerge.st', 'ModuleSetup.txt') + $kitSourceFiles
    $artifacts = foreach ($name in $kitNames) {
      Get-Item -LiteralPath (Join-Path $kitDirectory $name)
    }
    foreach ($artifact in $artifacts) {
      $kitHashes[$artifact.Name] = (Get-FileHash -LiteralPath $artifact.FullName -Algorithm SHA256).Hash
    }
    $archive = Join-Path $output 'motion-kit.zip'
    Compress-Archive -LiteralPath $artifacts.FullName -DestinationPath $archive
    $receipt.motionKit = [ordered]@{
      archive = [IO.Path]::GetFileName($archive)
      sha256 = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
      files = $kitHashes
    }
    $receipt | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $receiptPath -Encoding utf8
    Write-Output "Generated Motion bench kit: $archive"
  }
} finally { Pop-Location }
