param([switch]$SkipRestore)
$ErrorActionPreference="Stop"
Set-Location -LiteralPath $PSScriptRoot
. .\env.ps1
function Assert-VDStep([string] $stage){
 if($LASTEXITCODE -ne 0){throw "$stage failed ($LASTEXITCODE)"}
}
if(!$SkipRestore){
 dotnet restore Tests
 Assert-VDStep 'NuGet'
}
New-Item build -ItemType Directory -Force | Out-Null
dotnet publish Studio -c Release --no-restore -o release\VD-Studio-0.9.3 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false
Assert-VDStep 'publish'
python templates.py
Assert-VDStep 'templates'
$env:VD_TEMPLATES="$PWD\release\VD-Studio-0.9.3\空白模板"
$env:VD_091="$PWD\build\quality093"
$env:VD_TEST_OUT="$PWD\build\case"
dotnet test Tests --no-restore -c Release --logger "trx;LogFileName=validation.trx" --results-directory "$PWD\build"
Assert-VDStep 'xunit'
python Tests\independent.py
Assert-VDStep 'python'
python Tests\verify091.py
Assert-VDStep 'v0.9.3 reference'
