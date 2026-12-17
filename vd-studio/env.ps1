$env:DOTNET_CLI_HOME="$PSScriptRoot\.cache"
$env:NUGET_PACKAGES="$PSScriptRoot\.cache\packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
if(Test-Path "$PSScriptRoot\.sdk\dotnet.exe"){$env:DOTNET_ROOT="$PSScriptRoot\.sdk"; $env:Path="$env:DOTNET_ROOT;$env:Path"}
