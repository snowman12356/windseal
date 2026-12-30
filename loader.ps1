<#
Builds the mod loader, keeps it in loader\built, and writes its checksum down in app\loaders.txt, together with one of the source it was made from.
By that list Windseal knows its own loaders from others, and release.ps1 knows that the dxgi.dll it packs was made from the source beside it.
Test it after this, and pack it only then.
#>
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot; $built = "$src\loader\built"
. "$src\loader-source.ps1"
$version = ([regex]'LOADER_VERSION "(.+?)"').Match((Get-Content "$src\loader\src\version.h" -Raw)).Groups[1].Value
$work = Join-Path ([IO.Path]::GetTempPath()) ('windseal-loader-' + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $work | Out-Null
try {
    $made = Get-LoaderSource "$src\loader"
    $log = cmd /c "`"$src\loader\build.bat`" `"$work`"" 2>&1
    if ($LASTEXITCODE -or !(Test-Path "$work\dxgi.dll")) { $log | Select-Object -Last 20; exit 1 }
    New-Item -ItemType Directory $built -Force | Out-Null
    foreach ($x in 'dll', 'pdb') { Copy-Item "$work\dxgi.$x" "$built\dxgi.$x" -Force; Copy-Item "$work\dxgi.$x" "$built\dxgi $version.$x" -Force }
    $hash = (Get-FileHash "$built\dxgi.dll" -Algorithm SHA256).Hash.ToLower()
    $list = "$src\app\loaders.txt"
    $lines = @(Get-Content $list -Encoding UTF8 | Where-Object { $_ -notmatch ('^' + [regex]::Escape($version) + ' ') }) + "$version $hash # source $made"
    [IO.File]::WriteAllText($list, ($lines -join "`n") + "`n")
    "loader $version, $hash"
} finally { Remove-Item -LiteralPath $work -Recurse -Force -Confirm:$false }
