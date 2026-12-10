param(
  [switch]$NoBuild,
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
  foreach ($file in ($files | Where-Object { $_ } | Sort-Object -Unique)) {
    $hashes[$file] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
  }

  $suites = @(
    @{ name = 'offline'; project = 'tests/LogixTagRelay.Tests'; arguments = @() },
    @{ name = 'emulator'; project = 'tools/LogixTagRelay.Emulator'; arguments = @('--', '--self-test', 'true') }
  )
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
  $receipt | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'bench-receipt.json') -Encoding utf8
  Write-Output "Bench receipt and logs: $output"
  if (@($results).Count -ne $manifest.cases.Count -or @($results | Where-Object { $_.result -ne 'pass' -or $_.suiteExitCode -ne 0 }).Count) {
    throw 'Bench validation failed. See the receipt and suite logs.'
  }
} finally { Pop-Location }
