# PowerShell counterpart to scripts/env.sh for Windows development.
# Dot-source it in each shell before building or running the client:
#
#   . .\scripts\env.ps1
#
# It exports the same environment the Linux bootstrap relies on and points
# GODOT4 at the pinned Godot 4.7.2 .NET build under .tools/godot. The console
# variant is preferred because scripted headless runs capture its output;
# launch the editor with the plain executable when you want a GUI session.

$netrunner_root = Split-Path -Parent $PSScriptRoot
$netrunner_tools = Join-Path $netrunner_root '.tools'

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:NUGET_XMLDOC_MODE = 'skip'
$env:NETRUNNER_GODOT_DATA = Join-Path $netrunner_tools 'godot-data'

if (-not $env:GODOT4 -or -not (Test-Path $env:GODOT4)) {
    $godot_candidates = @(
        (Join-Path $netrunner_tools 'godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'),
        (Join-Path $netrunner_tools 'godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe')
    )
    $env:GODOT4 = $godot_candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

if ($env:GODOT4) {
    Write-Host "Godot: $env:GODOT4"
} else {
    Write-Warning 'No Godot executable found under .tools/godot. Install Godot 4.7.2 .NET (Windows mono build) there first; see the setup notes in README.md.'
}

Remove-Variable netrunner_root, netrunner_tools, godot_candidates -ErrorAction SilentlyContinue