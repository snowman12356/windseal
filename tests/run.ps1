<#
Builds the tests and runs them, several at a time, on throwaway copies in a work folder. Nothing touches your game, your mods or your settings.

  tests\run.ps1                      everything that can run on this PC
  tests\run.ps1 -Suites install,name only these

-Game   the game's Win64r folder. Only its D3D12 folder is copied, for the stand-in game. Found by itself when Steam has the game.
-Mods   a mods folder (the one with d3dx.ini) for the suites that read real mods: "keys", "mine" and a part of "extra"
-Work   where the copies go. Default: a folder in TEMP
-App    another copy of the app's source to test, for comparing versions
#>
param([string[]]$Suites, [string]$Game, [string]$Mods, [string]$Work = (Join-Path $env:TEMP 'windseal-tests'), [string]$App = (Join-Path $PSScriptRoot '..\app'), [string]$Drive = (Join-Path $PSScriptRoot 'break-test'), [string]$Loader = (Join-Path $PSScriptRoot '..\loader\built\dxgi.dll'), [int]$Seconds = 170)
$ErrorActionPreference = 'Stop'

$live = 'live', 'loadorder', 'letters', 'library', 'oddlive', 'character', 'hide', 'monkey 1 live', 'hunttest', 'shapetest'
$quiet = 'ask', 'backup', 'biglib', 'blender', 'busy', 'conform', 'conformprog', 'drop', 'errors', 'extra', 'find', 'hover', 'fetch', 'install', 'jobs', 'keys', 'legal', 'limits', 'make', 'manymods', 'menu', 'meshids', 'mine', 'mesh', 'mods', 'name', 'oddfolders', 'oddfuzz', 'oddgui', 'oddini', 'oddnames', 'oddold',
    'order', 'pages', 'people', 'picture', 'pictures', 'pivot', 'pivotplay', 'pivotsetup', 'rename', 'safe', 'selftest', 'shared', 'sizes', 'tools', 'trust', 'uninst', 'uninstui', 'versions', 'whenplay', 'windows', 'wire', 'monkey 1'

if (!$Game) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $libs = @($steam); $list = "$steam\steamapps\libraryfolders.vdf"
    if ($steam -and (Test-Path $list)) { $libs += [regex]::Matches((Get-Content $list -Raw), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' } }
    $Game = $libs | Where-Object { $_ } | ForEach-Object { "$_\steamapps\common\Where Winds Meet\Engine\Binaries\Win64r" } | Where-Object { Test-Path "$_\D3D12" } | Select-Object -First 1
}
$standin = Join-Path $PSScriptRoot 'ui\standin'
$canLive = (Test-Path "$standin\wwm.exe") -and (Test-Path $Loader) -and $Game -and (Test-Path "$Game\D3D12")
if (!$Suites) { $Suites = $quiet; if ($canLive) { $Suites = $live + $quiet } else { 'The live suites are left out: they need tests\ui\standin, loader\built\dxgi.dll and the game''s D3D12 folder.' } }

New-Item -ItemType Directory $Work -Force | Out-Null; $Work = (Resolve-Path $Work).Path; $bin = "$Work\bin"
$log = dotnet build "$Drive\drive.csproj" -c Release "-p:AppSrc=$((Resolve-Path $App).Path)" "-p:BaseIntermediateOutputPath=$Work/obj/" -o $bin 2>&1
if ($LASTEXITCODE) { $log | Select-Object -Last 20; exit 1 }

# every suite has a folder, a desktop, a stand-in game and shared memory of its own, so they can't get in each other's way
function New-Place($suite) {
    $dir = "$Work\run\" + ($suite -replace ' ', '_'); if (Test-Path $dir) { Get-ChildItem $dir -Recurse -File -Force | ForEach-Object { $_.IsReadOnly = $false }; Remove-Item $dir -Recurse -Force -Confirm:$false }
    New-Item -ItemType Directory "$dir\out", "$dir\hr\mods\Mods", "$dir\pub\Backgrounds" -Force | Out-Null
    if (Test-Path "$standin\wwm.exe") { Copy-Item "$standin\*" "$dir\hr" } else { Set-Content "$dir\hr\wwm.exe" 'not a real game' }
    if (Test-Path $Loader) { Copy-Item $Loader "$dir\hr\dxgi.dll" }
    if ($canLive -and $live -contains $suite) { Copy-Item "$Game\D3D12" "$dir\hr" -Recurse }
    Set-Content "$dir\hr\mods\d3dx.ini" "[Include]`r`ninclude_recursive = Mods`r`nexclude_recursive = DISABLED*`r`nexclude_recursive = desktop.ini`r`n"
    [IO.File]::WriteAllText("$dir\hr\wwm_dx12.ini", "[wwm-dx12]`r`nmods_dir = $dir\hr\mods`r`nmods_on = 1`r`n")
    $dir
}

$keep = @{}; foreach ($n in 'WWMTOOL_TEST_CLOSED', 'WWMTOOL_TEST_MEMORY', 'SIMFRAMES', 'SIMCROWD', 'DRIVE_SECONDS', 'DRIVE_DESK', 'TEST_MODS', 'HIDE_SET') { $keep[$n] = [Environment]::GetEnvironmentVariable($n) }
$waiting = New-Object System.Collections.ArrayList; foreach ($x in $Suites) { [void]$waiting.Add($x) }; $running = @(); $bad = @(); $skips = 0; $clock = [Diagnostics.Stopwatch]::StartNew()
try {
    $env:WWMTOOL_TEST_CLOSED = '1'; $env:SIMFRAMES = '100000000'; $env:DRIVE_SECONDS = "$Seconds"; $env:TEST_MODS = $Mods
    while ($waiting.Count -or $running) {
        $done = @($running | Where-Object { $_.p.HasExited }); $running = @($running | Where-Object { $done -notcontains $_ })
        foreach ($r in $done) {
            $file = "$($r.dir)\out\" + ($r.suite -replace ' ', '_') + '.txt'; $text = if (Test-Path $file) { @(Get-Content $file -Encoding UTF8) } else { @('no report') }
            $ok = $text[-1] -eq '== all fine'; if (!$ok) { $bad += $r.suite }
            '{0,-16} {1,4} ok {2,4} s  {3}' -f $r.suite, @($text -match '^ok ').Count, [int]($clock.Elapsed.TotalSeconds - $r.at), $(if ($ok) { '' } else { 'BROKEN' }); if (!$ok) { $text -notmatch '^(ok |      )' | Select-Object -First 12 | ForEach-Object { "    $_" } }
            $text -match '^\s+skipped' | ForEach-Object { $skips++; "    $($_.Trim())" }
        }
        $lives = @($running | Where-Object { $live -contains $_.suite }).Count
        $next = $waiting | Where-Object { $live -notcontains $_ -or $lives -lt 5 } | Select-Object -First 1
        if ($next -and $running.Count -lt [Math]::Max(2, [Environment]::ProcessorCount / 2)) {
            $waiting.Remove($next); $dir = New-Place $next; $env:WWMTOOL_TEST_MEMORY = 'Local\WwmHuntT-' + ($next -replace ' ', '_'); $env:DRIVE_DESK = 'test-' + ($next -replace ' ', '_'); $env:SIMCROWD = if ($next -eq 'character') { '1' } else { $null }
            $running += @{ suite = $next; dir = $dir; at = $clock.Elapsed.TotalSeconds; p = Start-Process "$bin\drive.exe" "--desk `"$dir\out`" `"$next`"" -PassThru -WindowStyle Hidden }
        } else { Start-Sleep -Milliseconds 150 }
    }
} finally { foreach ($n in $keep.Keys) { [Environment]::SetEnvironmentVariable($n, $keep[$n]) } }
"$($Suites.Count) suites in $([int]$clock.Elapsed.TotalSeconds) s, " + $(if ($bad) { "broken: $($bad -join ', ')" } else { 'all fine' }) + $(if ($skips) { ", but $skips skipped: see above" }); exit $bad.Count
