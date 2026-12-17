# 重新生成 Embedded\winrt-sdk.zip（升级 Microsoft.Windows.SDK.NET.Ref 后运行一次）
$ErrorActionPreference = 'Stop'
$proj = Split-Path -Parent $PSScriptRoot
$pkgRoot = Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.net.ref'
$pkg = Get-ChildItem -LiteralPath $pkgRoot -Directory |
    Where-Object { $_.Name -like '10.0.19041.*' } |
    Sort-Object { [version]$_.Name } -Descending |
    Select-Object -First 1
if (-not $pkg) { throw "找不到 Microsoft.Windows.SDK.NET.Ref 10.0.19041.* 包" }
$src = Join-Path $pkg.FullName 'lib\net8.0'
$outDir = Join-Path $proj 'Embedded'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$zipPath = Join-Path $outDir 'winrt-sdk.zip'
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }

Add-Type -AssemblyName System.IO.Compression
$fs = [IO.File]::Open($zipPath, [IO.FileMode]::CreateNew)
$zip = New-Object IO.Compression.ZipArchive($fs, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($name in @('WinRT.Runtime.dll', 'Microsoft.Windows.SDK.NET.dll')) {
        $entry = $zip.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
        $es = $entry.Open()
        try {
            $bytes = [IO.File]::ReadAllBytes((Join-Path $src $name))
            $es.Write($bytes, 0, $bytes.Length)
        } finally { $es.Dispose() }
    }
} finally {
    $zip.Dispose()
    $fs.Dispose()
}
Write-Host "已生成 $zipPath ($((Get-Item -LiteralPath $zipPath).Length) 字节)"