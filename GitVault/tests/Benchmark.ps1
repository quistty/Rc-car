param([string]$Source="$PSScriptRoot\..",[switch]$Baseline)
$ErrorActionPreference='Stop'
$dir=Join-Path ([IO.Path]::GetTempPath()) ("GitVault-bench-"+[guid]::NewGuid())
New-Item -ItemType Directory $dir | Out-Null
Write-Output $dir
Copy-Item "$Source\*.cs","$Source\*.xaml","$Source\*.csproj" $dir
Copy-Item "$PSScriptRoot\Scenario.cs.txt" "$dir\Scenario.cs"
Push-Location $dir
try {
    $p=Join-Path $dir 'MainWindow.xaml.cs'
    $s=[IO.File]::ReadAllText($p)
    if($s -notmatch 'Loaded\+=async') {throw 'Unexpected startup code'}
    [IO.File]::WriteAllText($p,($s -replace '(?m)^        Loaded\+=async.*','        Loaded+=async (_,_)=>await Benchmark();'))
    $p=Join-Path $dir 'GitService.cs'
    $s=[IO.File]::ReadAllText($p)
    [IO.File]::WriteAllText($p,$s.Replace('if (!p.Start())','using var sample = new Sample(args); if (!p.Start())'))
    if($Baseline){dotnet run -c Release -p:DefineConstants=BASELINE}
    else {dotnet run -c Release}
    Get-Content results.txt
    if($LASTEXITCODE -ne 0 -or (Get-Content results.txt -Tail 1) -ne 'PASS'){throw 'Scenario failed'}
} finally {Pop-Location}
