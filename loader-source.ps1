# one checksum for all the source a dxgi.dll is made from. The kind of line endings doesn't count, nor which PowerShell asks: those sort names differently
function Get-LoaderSource([string]$loader) {
    $latin = [Text.Encoding]::GetEncoding(28591); $sha = [Security.Cryptography.SHA256]::Create()
    $root = (Resolve-Path $loader).Path.TrimEnd('\')
    [string[]]$all = foreach ($f in Get-ChildItem "$root\src", "$root\minhook", "$root\build.bat" -Recurse -File | Where-Object Name -ne '.clang-format') {
        $b = $latin.GetBytes($latin.GetString([IO.File]::ReadAllBytes($f.FullName)).Replace("`r`n", "`n"))
        $f.FullName.Substring($root.Length).ToLowerInvariant() + ' ' + [BitConverter]::ToString($sha.ComputeHash($b))
    }
    [Array]::Sort($all, [StringComparer]::Ordinal)
    [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($all -join "`n"))).Replace('-', '').ToLowerInvariant()
}
