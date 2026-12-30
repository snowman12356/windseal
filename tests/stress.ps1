<#
The stress tests: impatient clicking, bad files, files that can't be written, things that aren't there, and big clean-ups.

  tests\stress.ps1                     all of them, side by side
  tests\stress.ps1 -Suites idfix,spam  only these. Suites of run.ps1 that need no game work here too

It works on throwaway copies in a folder in TEMP, on a hidden desktop. No game is started, not even the stand-in, and nothing touches your mods
or settings. Needs the .NET 10 SDK. CONTROLS.md lists every control, SMOKE-TEST.md is what a person has to check in the game.
#>
param([string[]]$Suites = @('every', 'badinput', 'huntspam', 'fornow', 'pointout', 'twins', 'farnpc', 'lods', 'lodwait', 'farpick', 'lit', 'twolooks', 'spam', 'cleanup', 'missing', 'idfix', 'map', 'setup', 'cando', 'logs', 'prefs', 'overlay', 'rows', 'blender'), [string]$Work = (Join-Path $env:TEMP 'windseal-stress'),
    [string]$App = (Join-Path $PSScriptRoot '..\app'), [string]$Loader = (Join-Path $PSScriptRoot '..\loader\built\dxgi.dll'), [int]$Seconds = 240)
$ErrorActionPreference = 'Stop'
$Suites = $Suites -split ','
if (!(Test-Path $Loader)) { 'This needs loader\built\dxgi.dll: it is copied, never started, so Windseal sees its loader.'; exit 1 }

New-Item -ItemType Directory $Work -Force | Out-Null; $Work = (Resolve-Path $Work).Path; $bin = "$Work\bin"
$log = dotnet build "$PSScriptRoot\break-test\drive.csproj" -c Release "-p:AppSrc=$((Resolve-Path $App).Path)" "-p:BaseIntermediateOutputPath=$Work\obj/" -o $bin 2>&1
if ($LASTEXITCODE) { $log | Select-Object -Last 20; exit 1 }

$names = 'WWMTOOL_TEST_CLOSED', 'WWMTOOL_TEST_MEMORY', 'DRIVE_SECONDS', 'DRIVE_DESK'; $keep = @{}; foreach ($n in $names) { $keep[$n] = [Environment]::GetEnvironmentVariable($n) }
$bad = @(); $skips = 0; $running = @(); $waiting = [Collections.ArrayList]@($Suites); $clock = [Diagnostics.Stopwatch]::StartNew()
$most = [Math]::Max(1, [Math]::Min(6, [Environment]::ProcessorCount / 2))
try {
    $env:WWMTOOL_TEST_CLOSED = '1'; $env:DRIVE_SECONDS = "$Seconds"
    while ($waiting.Count -or $running) {
        foreach ($r in @($running | Where-Object { $_.p.HasExited })) {
            $running = @($running | Where-Object { $_ -ne $r })
            $file = "$($r.dir)\out\$($r.name).txt"; $text = if (Test-Path $file) { @(Get-Content $file -Encoding UTF8) } else { @('no report') }
            $ok = $text[-1] -eq '== all fine'; if (!$ok) { $bad += $r.suite }
            '{0,-12} {1,4} ok {2,4} s  {3}' -f $r.suite, @($text -match '^ok ').Count, [int]($clock.Elapsed.TotalSeconds - $r.at), $(if ($ok) { '' } else { 'BROKEN' })
            $text -match '^(BREAK|      skipped|no report)' | ForEach-Object { "    $_" }; $skips += @($text -match '^      skipped').Count
            if (!$ok -and $text[-1] -notmatch '^==') { "    it stopped after: $($text[-1])" }
        }
        if (!$waiting.Count -or $running.Count -ge $most) { Start-Sleep -Milliseconds 100; continue }
        # every suite has a folder, a desktop and shared memory of its own. The folder looks like the game's, with a text file for wwm.exe
        $suite = $waiting[0]; $waiting.RemoveAt(0); $name = $suite -replace ' ', '_'; $dir = "$Work\run\$name"
        if (Test-Path $dir) { Get-ChildItem $dir -Recurse -File -Force | ForEach-Object { $_.IsReadOnly = $false }; Remove-Item $dir -Recurse -Force -Confirm:$false }
        New-Item -ItemType Directory "$dir\out", "$dir\hr\mods\Mods", "$dir\pub\Backgrounds" -Force | Out-Null
        Set-Content "$dir\hr\wwm.exe" 'not a real game'; Copy-Item $Loader "$dir\hr\dxgi.dll"
        Set-Content "$dir\hr\mods\d3dx.ini" "[Include]`r`ninclude_recursive = Mods`r`nexclude_recursive = DISABLED*`r`nexclude_recursive = desktop.ini`r`n"
        $env:WWMTOOL_TEST_MEMORY = "Local\WwmStress-$name"; $env:DRIVE_DESK = "stress-$name"
        $running += @{ suite = $suite; name = $name; dir = $dir; at = $clock.Elapsed.TotalSeconds; p = Start-Process "$bin\drive.exe" "--desk `"$dir\out`" `"$suite`"" -PassThru -WindowStyle Hidden }
    }
} finally { foreach ($n in $names) { [Environment]::SetEnvironmentVariable($n, $keep[$n]) } }
"$($Suites.Count) suites in $([int]$clock.Elapsed.TotalSeconds) s, " + $(if ($bad) { "broken: $($bad -join ', ')" } else { 'all fine' }) + $(if ($skips) { ", but $skips skipped: see above" }); exit $bad.Count
