# Makes the Windows installer and update files in dist. Needs the .NET 10 SDK, CMake and the Visual C++ build tools.
# -Version packs as another version than the one in Directory.Build.props.
# -Next keeps the release that is already in dist, so that the update from it can be a small one.
param([string]$Version, [switch]$Next)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Run { $program, $rest = $args; & $program @rest; if ($LASTEXITCODE) { throw "$program stopped with code $LASTEXITCODE" } }

if (-not $Version) { $Version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version }
Remove-Item -Recurse -Force publish -ErrorAction SilentlyContinue
if (-not $Next) { Remove-Item -Recurse -Force dist -ErrorAction SilentlyContinue }

Run cmake -S native/emuhost -B native/emuhost/build
Run cmake --build native/emuhost/build --config Release --parallel 4
# Compiled ahead of time, because otherwise everything is slow the first time it is used.
# The quotes matter: without them PowerShell takes -p:Name=value apart.
# Both programs share one folder and one copy of .NET, so the user needs to install nothing else.
Run dotnet publish src/Ggs.Cli -c Release "-p:Version=$Version" -r win-x64 --self-contained "-p:PublishReadyToRun=true" -o publish
Run dotnet publish src/Ggs.App -c Release "-p:Version=$Version" -r win-x64 --self-contained "-p:PublishReadyToRun=true" -o publish
Copy-Item native/emuhost/build/bin/ggs-emuhost.exe publish

Run dotnet tool restore
# The id is also the folder in %LOCALAPPDATA%. It must not be GGS, which holds the user's compiler and settings.
Run dotnet vpk pack --packId GgsStudio --packTitle GGS --packAuthors 'GGS contributors' --packVersion $Version `
  --packDir publish --mainExe Ggs.App.exe --icon src/Ggs.App/Assets/ggs.ico --runtime win-x64 --outputDir dist --noPortable
Get-ChildItem dist
