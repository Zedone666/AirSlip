$ErrorActionPreference = 'Stop'

powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Package
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE."
}

$size = (Get-Item -LiteralPath .\StickyNotes.exe).Length
Write-Host "StickyNotes.exe size: $size bytes"
if ($size -ge 512000) {
    throw "StickyNotes.exe must be smaller than 512000 bytes."
}

$reportPath = 'verify_ci.txt'
$process = Start-Process -FilePath .\StickyNotes.exe -ArgumentList "--verify","verify_ci.txt" -Wait -PassThru
Write-Host "EXIT=$($process.ExitCode)"

if (-not (Test-Path -LiteralPath $reportPath -PathType Leaf)) {
    throw "Self-test did not write $reportPath."
}

$report = Get-Content -LiteralPath $reportPath -Raw -Encoding UTF8
# Print the whole report without letting its text act as runner commands.
$logToken = [Guid]::NewGuid().ToString('N')
Write-Host "::stop-commands::$logToken"
try {
    Write-Host $report
}
finally {
    Write-Host "::${logToken}::"
}

if ($process.ExitCode -ne 0 -or $report -cnotmatch '(?m)^PASS:') {
    throw "Self-test failed. See the full $reportPath above."
}
