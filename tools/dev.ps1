#Requires -Version 7.0
<#
.SYNOPSIS
  Roxy development tasks behind a single entry point.

.DESCRIPTION
  Usage (-NoProfile keeps the user profile from loading and holding the process open):
    pwsh -NoProfile -File ./tools/dev.ps1 -List
    pwsh -NoProfile -File ./tools/dev.ps1 -Task Test
    pwsh -NoProfile -File ./tools/dev.ps1 -Task Test -Project Roxy.Entities.Tests -Configuration Release
    pwsh -NoProfile -File ./tools/dev.ps1 -Task Test -Verbose
    pwsh -NoProfile -File ./tools/dev.ps1 -Task Build -Configuration Release
    pwsh -NoProfile -File ./tools/dev.ps1 -Task CleanupCode            # only shows what it would do
    pwsh -NoProfile -File ./tools/dev.ps1 -Task CleanupCode -Apply     # modifies solution files
    pwsh -NoProfile -File ./tools/dev.ps1 -Task InspectCode
    pwsh -NoProfile -File ./tools/dev.ps1 -Task Validate -Apply        # full validation cycle
    pwsh -NoProfile -File ./tools/dev.ps1 -Task Benchmark              # quick benchmark pass (--quick)
    pwsh -NoProfile -File ./tools/dev.ps1 -Task Benchmark -Full        # full benchmark run; takes minutes
    pwsh -NoProfile -File ./tools/dev.ps1 -Task Pack                   # packs the runtime and verifies the package

  -Verbose prints the complete command output instead of the filtered summary.
  Any external command that exits with a nonzero code stops the script with exit code 1.
#>
[CmdletBinding(DefaultParameterSetName = 'List')]
param(
  [Parameter(Mandatory, ParameterSetName = 'Run')]
  [ValidateSet('Test', 'CleanupCode', 'InspectCode', 'Restore', 'Build', 'DiffCheck', 'AotSmoke', 'AotPublish',
    'Benchmark', 'Pack', 'Validate')]
  [string] $Task,

  [Parameter(ParameterSetName = 'List')]
  [switch] $List,

  [Parameter(ParameterSetName = 'Run')]
  [ValidateSet('Debug', 'Release')]
  [string] $Configuration = 'Debug',

  # Path to a .csproj (relative to the repository root) or a project name under tests/. Empty tests the solution.
  [Parameter(ParameterSetName = 'Run')]
  [string] $Project,

  # Required for CleanupCode (and the Validate cleanup step) to modify files.
  [Parameter(ParameterSetName = 'Run')]
  [switch] $Apply,

  # Runs the full benchmark mode instead of --quick.
  [Parameter(ParameterSetName = 'Run')]
  [switch] $Full
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$RepoRoot = Split-Path -Parent $PSScriptRoot
$Solution = 'Roxy.slnx'
$AotProject = 'tests/Roxy.Entities.AotSmoke/Roxy.Entities.AotSmoke.csproj'
$BenchmarkProject = 'benchmarks/Roxy.Entities.Benchmarks/Roxy.Entities.Benchmarks.csproj'
$FullOutput = [bool]$PSBoundParameters['Verbose']

$Tasks = [ordered]@{
  Test        = 'Runs dotnet test on the solution or on the project given by -Project (-Configuration).'
  CleanupCode = 'jb cleanupcode (Full Cleanup) on the solution; requires -Apply, otherwise only shows what it would do.'
  InspectCode = 'jb inspectcode on the solution; shows the last 40 non-empty lines and counts the findings.'
  Restore     = 'dotnet restore of the solution.'
  Build       = 'dotnet build of the solution (-Configuration).'
  DiffCheck   = 'git diff --check (whitespace errors and conflict markers).'
  AotSmoke    = 'Runs the Roxy.Entities.AotSmoke smoke test under JIT (Release).'
  AotPublish  = 'Publishes the smoke test with NativeAOT (Release) to artifacts/aot/<rid> and runs the binary.'
  Benchmark   = 'Runs Roxy.Entities.Benchmarks in Release with --quick, or the full mode with -Full.'
  Pack        = 'Packs Roxy.Entities (Release) into artifacts/packages and verifies the generator ships inside it.'
  Validate    = 'Validation cycle: cleanup (with -Apply), inspection, build, Debug and Release tests, diff check.'
}

# Runs an external command, capturing its output and exit code before any filtering.
function Invoke-Native {
  param(
    [Parameter(Mandatory)] [string] $FilePath,
    [string[]] $Arguments = @()
  )

  $quoted = foreach ($argument in $Arguments) {
    if ($argument -match '\s') { '"' + $argument + '"' } else { $argument }
  }
  $display = (@($FilePath) + @($quoted)) -join ' '
  Write-Host "> $display" -ForegroundColor DarkGray
  $previous = $ErrorActionPreference
  # Redirected stderr lines must not terminate the script; the exit code decides the outcome.
  $ErrorActionPreference = 'Continue'
  try {
    $output = @(& $FilePath @Arguments 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
  }
  finally {
    $ErrorActionPreference = $previous
  }

  [pscustomobject]@{ Output = $output; ExitCode = $exitCode; Command = $display }
}

# Prints the complete output (-Verbose) or the filtered summary. Filters read lines through $input.
function Write-CommandOutput {
  param(
    [Parameter(Mandatory)] $Result,
    [scriptblock] $Filter = { $input }
  )

  $lines = if ($FullOutput) { $Result.Output } else { $Result.Output | & $Filter }
  $lines | ForEach-Object { Write-Host $_ }
}

function Assert-Success {
  param([Parameter(Mandatory)] $Result)

  if ($Result.ExitCode -ne 0) {
    if (-not $FullOutput) {
      # The filtered summary may omit the cause; show the tail of the output for diagnosis.
      Write-Host 'Last output lines:' -ForegroundColor Yellow
      $Result.Output | Where-Object { $_ -notmatch '^\s*$' } | Select-Object -Last 15 | ForEach-Object { Write-Host "  $_" }
    }

    throw "Failed (exit code $($Result.ExitCode)): $($Result.Command)"
  }
}

function Write-Step {
  param([Parameter(Mandatory)] [string] $Message)
  Write-Host ''
  Write-Host "== $Message" -ForegroundColor Cyan
}

function Resolve-TestTarget {
  param([string] $Name)

  if (-not $Name) {
    return @('--solution', $Solution)
  }

  if (Test-Path -LiteralPath (Join-Path $RepoRoot $Name) -PathType Leaf) {
    return @('--project', $Name)
  }

  $candidate = "tests/$Name/$Name.csproj"
  if (Test-Path -LiteralPath (Join-Path $RepoRoot $candidate) -PathType Leaf) {
    return @('--project', $candidate)
  }

  throw "Test project not found: '$Name'. Pass a .csproj relative to the repository root or a project name under tests/."
}

function Invoke-Test {
  param(
    [string] $TargetProject,
    [string] $TestConfiguration = $Configuration
  )

  $target = Resolve-TestTarget $TargetProject
  Write-Step "Tests ($($target[1]), $TestConfiguration)"
  $arguments = @('test') + $target + @('-c', $TestConfiguration, '--', '--minimum-expected-tests', '1')
  $result = Invoke-Native dotnet $arguments
  Write-CommandOutput $result {
    $input | Where-Object { $_ -match 'error|failed|total:|succeeded:|skipped:|Assert|Passed!|Failed!' }
  }
  Assert-Success $result
}

function Invoke-CleanupCode {
  Write-Step 'Code cleanup (jb cleanupcode)'
  $arguments = @('cleanupcode', '--profile=Built-in: Full Cleanup', $Solution)
  if (-not $Apply) {
    Write-Host 'Dry run: no files were changed. Use -Apply to run:' -ForegroundColor Yellow
    Write-Host '  jb cleanupcode "--profile=Built-in: Full Cleanup" Roxy.slnx'
    Write-Host 'The cleanup reformats every C# file in the solution. Current working tree state:'
    $status = Invoke-Native git @('status', '--short')
    Assert-Success $status
    if ($status.Output.Count -eq 0) { Write-Host '  (clean working tree)' } else { $status.Output | ForEach-Object { Write-Host "  $_" } }
    return
  }

  $result = Invoke-Native jb $arguments
  Write-CommandOutput $result { $input | Where-Object { $_ -match 'error|warn' } }
  Assert-Success $result

  $status = Invoke-Native git @('status', '--short')
  Write-CommandOutput $status
  Assert-Success $status
  $diff = Invoke-Native git @('diff', '--stat')
  Write-CommandOutput $diff
  Assert-Success $diff
}

function Invoke-InspectCode {
  Write-Step 'Code inspection (jb inspectcode)'
  $result = Invoke-Native jb @('inspectcode', $Solution, '--stdout', '--format=Text')
  Write-CommandOutput $result { $input | Where-Object { $_ -notmatch '^\s*$' } | Select-Object -Last 40 }
  Assert-Success $result
  # In the Text format each finding is an indented "path:line message" line.
  $issues = @($result.Output | Where-Object { $_ -match '^\s+\S.*:\d+\s' }).Count
  $color = if ($issues -eq 0) { 'Green' } else { 'Yellow' }
  Write-Host "Findings: $issues" -ForegroundColor $color
}

function Invoke-Restore {
  Write-Step 'Restore'
  $result = Invoke-Native dotnet @('restore', $Solution)
  Write-CommandOutput $result { $input | Where-Object { $_ -match 'error|warn' } | Select-Object -First 20 }
  Assert-Success $result
}

function Invoke-Build {
  param([string] $BuildConfiguration = $Configuration)

  Write-Step "Build ($BuildConfiguration)"
  $result = Invoke-Native dotnet @('build', $Solution, '-c', $BuildConfiguration)
  Write-CommandOutput $result {
    $input | Where-Object { $_ -match ': (error|warning) |Build succeeded|Build FAILED|Warning\(s\)|Error\(s\)' }
  }
  Assert-Success $result
}

function Invoke-DiffCheck {
  Write-Step 'git diff --check'
  $untracked = Invoke-Native git @('ls-files', '--others', '--exclude-standard')
  Assert-Success $untracked
  if ($untracked.Output.Count -gt 0) {
    Write-Host "Warning: $($untracked.Output.Count) untracked file(s) are not covered by diff --check." -ForegroundColor Yellow
  }

  $result = Invoke-Native git @('diff', '--check')
  Write-CommandOutput $result
  Assert-Success $result
  Write-Host 'No whitespace problems.' -ForegroundColor Green
}

function Invoke-AotSmoke {
  Write-Step 'JIT smoke test (Release)'
  $result = Invoke-Native dotnet @('run', '--project', $AotProject, '-c', 'Release')
  Write-CommandOutput $result { $input | Select-Object -Last 20 }
  Assert-Success $result
}

# The Visual Studio environment scripts used by the NativeAOT linker call vswhere.exe through PATH.
# When the Installer folder is missing from PATH, add it for this process only; nothing persistent changes.
function Initialize-VsWhere {
  if (-not $IsWindows -or (Get-Command vswhere.exe -ErrorAction SilentlyContinue)) {
    return
  }

  $installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
  if (-not (Test-Path -LiteralPath (Join-Path $installer 'vswhere.exe') -PathType Leaf)) {
    Write-Host "Warning: vswhere.exe was not found on PATH or in '$installer'; NativeAOT linking may fail." -ForegroundColor Yellow
    return
  }

  $env:PATH = "$installer;$env:PATH"
  Write-Host "vswhere.exe added to PATH for this run: $installer" -ForegroundColor DarkGray
}

function Invoke-AotPublish {
  Initialize-VsWhere
  $rid = if ($IsWindows) { 'win-x64' } else { 'linux-x64' }
  $outputDirectory = "artifacts/aot/$rid"
  Write-Step "NativeAOT publish ($rid)"
  $publish = Invoke-Native dotnet @('publish', $AotProject, '-c', 'Release', '-r', $rid, '-o', $outputDirectory)
  Write-CommandOutput $publish { $input | Where-Object { $_ -match ': (error|warning) |->' } }
  Assert-Success $publish

  $extension = if ($IsWindows) { '.exe' } else { '' }
  $executable = Join-Path $RepoRoot "$outputDirectory/Roxy.Entities.AotSmoke$extension"
  Write-Step 'Native run'
  $run = Invoke-Native $executable
  Write-CommandOutput $run { $input | Select-Object -Last 20 }
  Assert-Success $run
}

function Invoke-Benchmark {
  $mode = if ($Full) { 'full' } else { 'quick' }
  Write-Step "Benchmarks ($mode, Release)"
  if ($Full) {
    Write-Host 'The full mode includes one million entities and takes several minutes; output appears at the end.' -ForegroundColor Yellow
  }

  $arguments = @('run', '--project', $BenchmarkProject, '-c', 'Release')
  if (-not $Full) {
    $arguments += @('--', '--quick')
  }

  $result = Invoke-Native dotnet $arguments
  # The summary keeps the run context and one line per scenario; -Verbose adds samples and snapshots.
  Write-CommandOutput $result {
    $input | Where-Object { $_ -match '^(runtime|os|cpu|configuration|tiered|position)|^[a-z-]+/|matched' }
  }
  Assert-Success $result
}

function Invoke-Pack {
  Write-Step 'Pack (Release)'
  $output = 'artifacts/packages'
  $result = Invoke-Native dotnet @('pack', 'source/Roxy.Entities/Roxy.Entities.csproj', '-c', 'Release', '-o', $output)
  Write-CommandOutput $result { $input | Where-Object { $_ -match ': (error|warning) |Successfully created' } }
  Assert-Success $result

  $package = Get-ChildItem (Join-Path $RepoRoot $output) -Filter 'Roxy.Entities.*.nupkg' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if (-not $package) {
    throw "No Roxy.Entities package was produced in $output."
  }

  Add-Type -AssemblyName System.IO.Compression.FileSystem
  $archive = [System.IO.Compression.ZipFile]::OpenRead($package.FullName)
  try {
    $entries = @($archive.Entries | ForEach-Object { $_.FullName })
    $nuspec = $archive.Entries | Where-Object { $_.FullName -like '*.nuspec' } | Select-Object -First 1
    $reader = [System.IO.StreamReader]::new($nuspec.Open())
    try { $manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
  }
  finally {
    $archive.Dispose()
  }

  # The single-package contract: the analyzers and the code fixes are inside, nothing else rides along with
  # them, and nothing they need leaks out as a dependency.
  $expected = @(
    'analyzers/dotnet/cs/Roxy.Entities.CodeAnalysis.CodeFixes.dll',
    'analyzers/dotnet/cs/Roxy.Entities.CodeAnalysis.dll'
  )
  foreach ($analyzer in $expected) {
    if ($entries -notcontains $analyzer) {
      throw "The package does not contain $analyzer."
    }
  }

  $unexpected = @($entries | Where-Object { $_ -like 'analyzers/*' -and $expected -notcontains $_ })
  if ($unexpected.Count -ne 0) {
    throw "The package contains unexpected analyzer files: $($unexpected -join ', ')."
  }

  if ($entries -notcontains 'lib/net10.0/Roxy.Entities.dll') {
    throw 'The package does not contain lib/net10.0/Roxy.Entities.dll.'
  }

  if ($manifest -match '<dependency ') {
    throw 'The package declares dependencies; the runtime must have none and the generator dependencies stay private.'
  }

  Write-Host "Package verified: $($package.Name) ($($package.Length) bytes)" -ForegroundColor Green
  $entries | Where-Object { $_ -match '^(lib|analyzers)/' } | ForEach-Object { Write-Host "  $_" }
}

function Invoke-Validate {
  if (-not $Apply) {
    Write-Host 'Validate without -Apply: the cleanup step is only simulated.' -ForegroundColor Yellow
  }

  Invoke-CleanupCode
  Invoke-InspectCode
  Invoke-Build
  Invoke-Test -TestConfiguration Debug
  Invoke-Test -TestConfiguration Release
  Invoke-DiffCheck
}

function Show-TaskList {
  Write-Host 'Available tasks (pwsh -NoProfile -File ./tools/dev.ps1 -Task <name>):'
  foreach ($entry in $Tasks.GetEnumerator()) {
    Write-Host ('  {0,-12} {1}' -f $entry.Key, $entry.Value)
  }

  Write-Host ''
  Write-Host 'Options: -Configuration Debug|Release, -Project <csproj or name under tests/>, -Apply, -Full, -Verbose.'
}

if ($PSCmdlet.ParameterSetName -eq 'List') {
  Show-TaskList
  exit 0
}

Push-Location $RepoRoot
try {
  switch ($Task) {
    'Test' { Invoke-Test -TargetProject $Project }
    'CleanupCode' { Invoke-CleanupCode }
    'InspectCode' { Invoke-InspectCode }
    'Restore' { Invoke-Restore }
    'Build' { Invoke-Build }
    'DiffCheck' { Invoke-DiffCheck }
    'AotSmoke' { Invoke-AotSmoke }
    'AotPublish' { Invoke-AotPublish }
    'Benchmark' { Invoke-Benchmark }
    'Pack' { Invoke-Pack }
    'Validate' { Invoke-Validate }
  }

  Write-Host ''
  Write-Host "Task '$Task' completed." -ForegroundColor Green
  exit 0
}
catch {
  Write-Host ''
  Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red
  exit 1
}
finally {
  Pop-Location
}
