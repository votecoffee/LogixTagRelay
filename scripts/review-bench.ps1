param(
  [Parameter(Mandatory)]
  [string]$BenchDirectory,
  [switch]$Initialize
)

$ErrorActionPreference = 'Stop'
$directory = (Get-Item -LiteralPath $BenchDirectory).FullName
$receiptPath = Join-Path $directory 'bench-receipt.json'
$resultsPath = Join-Path $directory 'hardware-results.json'

function Get-FileSha256([string]$path) {
  (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}

function Get-BenchFile([string]$relativePath) {
  $path = $directory
  foreach ($part in ($relativePath -split '[/\\]')) {
    if ($part -in @('', '.', '..') -or $part.Contains(':')) {
      throw "The path '$relativePath' must be relative to the bench directory."
    }
    $path = Join-Path $path $part
    $item = Get-Item -LiteralPath $path -Force
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
      throw "The path '$relativePath' must refer to a regular file inside the bench directory."
    }
  }
  if ($item.PSIsContainer) { throw "Expected a file at $relativePath." }
  $item.FullName
}

function Format-Cell([string]$value) {
  if ([string]::IsNullOrWhiteSpace($value)) { return '—' }
  [Net.WebUtility]::HtmlEncode(($value -replace '\r?\n|\r', ' ')).Replace('|', '&#124;')
}

$receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
$receiptHash = Get-FileSha256 $receiptPath
$caseIds = @($receipt.results.id)
$studioIds = @('routine-import', 'routine-reexport')
if ($receipt.manifestVersion -ne 1 -or $receipt.commit -notmatch '^[a-f0-9]{40}$' -or
    !$caseIds.Count -or @($caseIds | Where-Object { $_ -notmatch '^[a-z0-9]+(-[a-z0-9]+)*$' }).Count -or
    @($caseIds | Sort-Object -Unique).Count -ne $caseIds.Count) {
  throw 'The bench receipt has an unsupported version, commit, or case list.'
}

if ($receipt.motionKit) {
  $kitPath = Get-BenchFile $receipt.motionKit.archive
  if ((Get-FileSha256 $kitPath) -ne $receipt.motionKit.sha256) {
    throw 'The Motion kit archive does not match the bench receipt.'
  }
}

$targetFields = [ordered]@{
  controller = 'Controller catalog and firmware'
  communicationModule = 'Communication module catalog and firmware'
  route = 'Controller route'
  host = 'Host OS'
  package = 'Runtime package/build'
  studioVersion = 'Studio 5000 version'
}

if ($Initialize) {
  $target = [ordered]@{}
  foreach ($key in $targetFields.Keys) { $target[$key] = '' }
  $template = [ordered]@{
    schemaVersion = 1
    benchReceiptSha256 = $receiptHash
    target = $target
    studio5000 = @($studioIds | ForEach-Object {
      [ordered]@{ id = $_; outcome = 'not-run'; observed = ''; evidence = @() }
    })
    controller = @($caseIds | ForEach-Object {
      [ordered]@{ id = $_; outcome = 'not-run'; observed = ''; restore = ''; evidence = @() }
    })
  }
  $json = ($template | ConvertTo-Json -Depth 6) + "`n"
  New-Item -Path $resultsPath -ItemType File -Value $json | Out-Null
  Write-Output "Created $resultsPath"
  return
}

$results = Get-Content -LiteralPath $resultsPath -Raw | ConvertFrom-Json
if ($results.schemaVersion -ne 1 -or $results.benchReceiptSha256 -ne $receiptHash) {
  throw 'The hardware results do not match this bench receipt.'
}

$evidenceHashes = [ordered]@{}
function Get-ReviewedCases($entries, [string[]]$ids, [switch]$Controller) {
  if (@($entries).Count -ne $ids.Count) {
    throw "Expected one result for each of these cases ($($ids -join ', '))."
  }
  foreach ($id in $ids) {
    $matchesForCase = @($entries | Where-Object id -CEQ $id)
    if ($matchesForCase.Count -ne 1) { throw "Expected one result for case '$id'." }
    $entry = $matchesForCase[0]
    if ($entry.outcome -cnotin @('pass', 'fail', 'blocked', 'not-run')) {
      throw "Unknown outcome for case '$id'."
    }
    $attempted = $entry.outcome -in @('pass', 'fail')
    if ($entry.outcome -ne 'not-run' -and [string]::IsNullOrWhiteSpace($entry.observed)) {
      throw "Record the observation or blocker for case '$id'."
    }
    if ($attempted -and !$entry.evidence.Count) {
      throw "Record at least one evidence file for case '$id'."
    }
    if ($attempted -and $Controller -and [string]::IsNullOrWhiteSpace($entry.restore)) {
      throw "Record the restore or readback status for case '$id'."
    }
    foreach ($file in $entry.evidence) {
      $key = $file.Replace('\', '/')
      if (!$evidenceHashes.Contains($key)) {
        $evidenceHashes[$key] = Get-FileSha256 (Get-BenchFile $file)
      }
    }
    $entry
  }
}

$studio = @(Get-ReviewedCases $results.studio5000 $studioIds)
$controller = @(Get-ReviewedCases $results.controller $caseIds -Controller)
$attemptedController = @($controller | Where-Object outcome -In @('pass', 'fail'))
$attemptedStudio = @($studio | Where-Object outcome -In @('pass', 'fail'))
if ($attemptedController.Count) {
  foreach ($key in 'controller', 'communicationModule', 'route', 'host', 'package') {
    if ([string]::IsNullOrWhiteSpace($results.target.$key)) { throw "Complete target field '$key'." }
  }
}
if ($attemptedStudio.Count -and [string]::IsNullOrWhiteSpace($results.target.studioVersion)) {
  throw "Complete target field 'studioVersion'."
}

'# Bench acceptance review'
''
'| Provenance | Value |'
'| --- | --- |'
"| Source commit | ``$($receipt.commit)`` |"
"| Offline receipt SHA-256 | ``$receiptHash`` |"
if ($receipt.motionKit) { "| Motion kit SHA-256 | ``$($receipt.motionKit.sha256)`` |" }
if ($receipt.workingTreeDirty) { '' }
if ($receipt.workingTreeDirty) { 'The offline receipt records a modified working tree.' }
''
'## Bench target'
''
'| Field | Value |'
'| --- | --- |'
foreach ($key in $targetFields.Keys) {
  "| $($targetFields[$key]) | $(Format-Cell $results.target.$key) |"
}
''
'## Studio 5000'
''
'| Check | Outcome | Observation | Evidence |'
'| --- | --- | --- | --- |'
foreach ($entry in $studio) {
  "| $($entry.id) | $($entry.outcome) | $(Format-Cell $entry.observed) | $(Format-Cell ($entry.evidence -join ', ')) |"
}
''
'## Controller cases'
''
'| Case | Offline | Controller | Observation | Restore / readback | Evidence |'
'| --- | --- | --- | --- | --- | --- |'
for ($index = 0; $index -lt $controller.Count; $index++) {
  $entry = $controller[$index]
  $offline = $receipt.results[$index]
  $offlineStatus = if ($offline.suiteExitCode -eq 0) { $offline.result } else { 'suite failed' }
  "| $($entry.id) | $(Format-Cell $offlineStatus) | $($entry.outcome) | $(Format-Cell $entry.observed) | $(Format-Cell $entry.restore) | $(Format-Cell ($entry.evidence -join ', ')) |"
}
if ($evidenceHashes.Count) {
  ''
  '## Evidence files'
  ''
  '| File | SHA-256 |'
  '| --- | --- |'
  foreach ($file in $evidenceHashes.Keys) {
    "| $(Format-Cell $file) | ``$($evidenceHashes[$file])`` |"
  }
}
