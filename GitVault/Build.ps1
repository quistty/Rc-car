$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0 and restart PowerShell.'
}
dotnet publish GitVault.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o bin\Standalone
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Host 'Executable: bin\Standalone\GitVault.exe'
