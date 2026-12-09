# Компилятор C# поновее (Roslyn): C# 7.3 для того же .NET Framework 4.x — у людей ничего не меняется.
# Скачивается один раз с nuget.org (официальный пакет Microsoft) в папку roslyn рядом со скриптом.
# Печатает путь к csc.exe. Если скачать не удалось — печатает пустую строку и выходит с кодом 1.
param([string]$Dir = (Join-Path $PSScriptRoot 'roslyn'))
$ErrorActionPreference = 'Stop'
$ver = '4.11.0'
$csc = Join-Path $Dir 'csc.exe'
$mark = Join-Path $Dir "version-$ver.txt"
if ((Test-Path -LiteralPath $csc) -and (Test-Path -LiteralPath $mark)) { $csc; exit 0 }
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $tmp = Join-Path ([IO.Path]::GetTempPath()) "roslyn-$ver-$PID.nupkg"
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers.toolset/$ver/microsoft.net.compilers.toolset.$ver.nupkg"
    (New-Object Net.WebClient).DownloadFile($url, $tmp)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $Dir) { Remove-Item -LiteralPath $Dir -Recurse -Force }
    New-Item -ItemType Directory -Path $Dir -Force | Out-Null
    $zip = [IO.Compression.ZipFile]::OpenRead($tmp)
    try {
        foreach ($e in $zip.Entries) {
            if ($e.FullName -notlike 'tasks/net472/*' -or -not $e.Name) { continue }
            $out = Join-Path $Dir ($e.FullName.Substring('tasks/net472/'.Length) -replace '/', '\')
            New-Item -ItemType Directory -Path (Split-Path $out) -Force | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $out, $true)
        }
    } finally { $zip.Dispose(); Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
    # компилятор должен быть подписан Microsoft
    $sig = Get-AuthenticodeSignature -LiteralPath $csc
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw "csc.exe не подписан Microsoft ($($sig.Status))" }
    Set-Content -LiteralPath $mark -Value $ver
    $csc
} catch {
    [Console]::Error.WriteLine("roslyn: " + $_.Exception.Message)
    if (Test-Path -LiteralPath $Dir) { Remove-Item -LiteralPath $Dir -Recurse -Force -ErrorAction SilentlyContinue }
    ''
    exit 1
}
