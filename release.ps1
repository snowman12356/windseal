<#
Builds Windseal and packs a release: a folder, a zip of it, and the zip's SHA-256. It uploads nothing.

  release.ps1               into the project's Release folder
  release.ps1 -Out <folder> somewhere else

What goes in is what app\legal\shipped.txt names, and nothing more. The loader is the tested one in loader\built, and only if loader.ps1 made it
from the very source that goes along with it.
#>
param([string]$Out = (Join-Path $PSScriptRoot '..\..\Release'))
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$version = ([regex]'<Version>(.+?)</Version>').Match((Get-Content "$src\app\WwmModTool.csproj" -Raw)).Groups[1].Value.Replace('-', ' ')
$name = "Windseal $version"
New-Item -ItemType Directory $Out -Force | Out-Null; $Out = (Resolve-Path $Out).Path
$dir = "$Out\$name"; $zip = "$dir.zip"
if ((Test-Path $dir) -or (Test-Path $zip)) { "$name is already in $Out. Raise the version, or move the old one away."; exit 1 }
if ((Get-Content "$src\release-docs\CHANGES.txt") -notcontains $version) { "release-docs\CHANGES.txt says nothing about $version."; exit 1 }

# the loader and the source beside it have to be the same version
$want = ([regex]'LOADER_VERSION "(.+?)"').Match((Get-Content "$src\loader\src\version.h" -Raw)).Groups[1].Value
$have = (Get-Item "$src\loader\built\dxgi.dll").VersionInfo.FileVersion
if ($have -ne $want) { "loader\built\dxgi.dll is $have, but its source is $want. Build and test it first."; exit 1 }

. "$src\loader-source.ps1"
$dll = (Get-FileHash "$src\loader\built\dxgi.dll" -Algorithm SHA256).Hash.ToLower()
if ((Get-Content "$src\app\loaders.txt") -notcontains "$want $dll # source $(Get-LoaderSource "$src\loader")") { "loader\built\dxgi.dll wasn't made by loader.ps1 from the source that is here now. Run loader.ps1, test it, and try again."; exit 1 }

if (!(Test-Path "$src\loader\built\dxgi.pdb")) { 'loader\built\dxgi.pdb is missing: without it a crash on someone else''s PC can''t be traced to a line.'; exit 1 }

$work = Join-Path ([IO.Path]::GetTempPath()) ("windseal-release-" + [guid]::NewGuid().ToString('N'))
try {
    $log = dotnet publish "$src\app\WwmModTool.csproj" -c Release "-p:BaseIntermediateOutputPath=$work\obj/" "-p:BaseOutputPath=$work\bin/" -o "$work\out" 2>&1
    if ($LASTEXITCODE) { $log | Select-Object -Last 20; exit 1 }
    $pack = "$work\$name"; New-Item -ItemType Directory $pack | Out-Null
    Copy-Item "$work\out\Windseal.exe" $pack
    $list = @(Get-Content "$src\app\legal\shipped.txt" | Where-Object { $_.Trim() } | ForEach-Object { $_.Trim() })
    foreach ($f in $list) {
        $from = switch -Regex ($f) {
            '^Loader\\dxgi\.dll$' { 'loader\built\dxgi.dll'; break }
            '^Loader\\' { $f; break }
            '^Source\\' { 'app' + $f.Substring(6); break }
            '^Licenses\\' { 'app\legal' + $f.Substring(8); break }
            '^(README|CHANGES)\.txt$' { "release-docs\$f"; break }
            default { "app\legal\$f" }
        }
        New-Item -ItemType Directory (Split-Path "$pack\$f") -Force | Out-Null
        Copy-Item -LiteralPath "$src\$from" "$pack\$f"
    }
    # nothing in it may name this PC's user or folders
    $names = @($env:USERPROFILE, (Split-Path $env:USERPROFILE -Leaf), (Resolve-Path "$src\..\..").Path, 'raw.githubusercontent.com/snowman12356') | Where-Object { $_ }
    $latin = [Text.Encoding]::GetEncoding(28591)
    foreach ($f in Get-ChildItem $pack -Recurse -File) {
        $b = [IO.File]::ReadAllBytes($f.FullName)
        # the line numbers inside the program are packed, so they are unpacked first
        $packed = if ($f.Extension -eq '.exe') {
            $all = $latin.GetString($b)
            for ($i = $all.IndexOf('MPDB', [StringComparison]::Ordinal); $i -ge 0; $i = $all.IndexOf('MPDB', $i + 4, [StringComparison]::Ordinal)) {
                try {
                    $z = [IO.Compression.DeflateStream]::new([IO.MemoryStream]::new($b, $i + 8, $b.Length - $i - 8), [IO.Compression.CompressionMode]::Decompress)
                    $o = [IO.MemoryStream]::new(); $z.CopyTo($o); $latin.GetString($o.ToArray())
                } catch { }   # those four letters, but something else
            }
        }
        foreach ($t in @($packed | Where-Object { $_ }) + [Text.Encoding]::GetEncoding(28591).GetString($b), [Text.Encoding]::Unicode.GetString($b), [Text.Encoding]::Unicode.GetString($b, [Math]::Min(1, $b.Length), [Math]::Max(0, $b.Length - 1))) {
            foreach ($n in $names) { if ($t.IndexOf($n, [StringComparison]::OrdinalIgnoreCase) -ge 0) { "$($f.Name) holds a path from this PC. Nothing was packed."; exit 1 } }
        }
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($pack, "$work\$name.zip", 'Optimal', $true)
    Copy-Item $pack $Out -Recurse; Copy-Item "$work\$name.zip" $zip
    # what turns "dxgi.dll+0x1234" in a problem report into a line of source. Only for whoever looks at reports, so not in the zip
    New-Item -ItemType Directory "$Out\$name symbols (keep, not for upload)" | Out-Null
    Copy-Item "$src\loader\built\dxgi.dll", "$src\loader\built\dxgi.pdb" "$Out\$name symbols (keep, not for upload)"
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
    [IO.File]::WriteAllText("$zip.sha256", "$hash *$name.zip`n")
    "$name, $($list.Count + 1) files, $([Math]::Round((Get-Item $zip).Length / 1MB, 1)) MB: $zip"; "SHA-256 $hash"
} finally { if (Test-Path $work) { Remove-Item $work -Recurse -Force -Confirm:$false } }
