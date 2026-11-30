param(
    [switch]$Package
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$exePath = Join-Path $root "StickyNotes.exe"
$manifestPath = Join-Path $root "app.manifest"
$iconPath = Join-Path $root "assets\app.ico"
$srcFiles = Get-ChildItem (Join-Path $root "src") -Filter "*.cs" | ForEach-Object { $_.FullName }

$args = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu",
    "/win32manifest:$manifestPath",
    "/reference:System.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Web.Extensions.dll",
    "/out:$exePath"
)
if (Test-Path $iconPath) {
    $args += "/win32icon:$iconPath"
}
$args += $srcFiles

Write-Host "Building StickyNotes.exe..."
& $csc @args
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

$item = Get-Item $exePath
Write-Host ("Built {0} ({1} bytes, version {2})" -f $item.FullName, $item.Length, $item.VersionInfo.FileVersion)

if ($Package) {
    $zipPath = Join-Path $root "StickyNotes-Windows.zip"
    if (Test-Path $zipPath) {
        Remove-Item $zipPath -Force
    }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $exePath, "StickyNotes.exe", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        $guidePath = Join-Path $root "使用说明.txt"
        if (Test-Path $guidePath) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $guidePath, "使用说明.txt", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
        $guideEnPath = Join-Path $root "UserGuide.txt"
        if (Test-Path $guideEnPath) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $guideEnPath, "UserGuide.txt", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    }
    finally {
        $zip.Dispose()
    }
    Write-Host ("Packaged {0}" -f $zipPath)
}
