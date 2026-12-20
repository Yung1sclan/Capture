$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet publish './Capture.csproj' -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:UseSharedCompilation=false -p:DebugType=None -o bin/portable
    if ($LASTEXITCODE) { throw 'Publish failed' }
    Copy-Item -LiteralPath 'bin/portable/Capture.exe' -Destination 'bin/Capture.exe' -Force
    Get-FileHash 'bin/Capture.exe' -Algorithm SHA256
} finally {
    Pop-Location
}
