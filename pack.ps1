# Makes the Windows installer in dist. Needs the .NET 10 SDK, CMake and the Visual C++ build tools.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Run { $program, $rest = $args; & $program @rest; if ($LASTEXITCODE) { throw "$program stopped with code $LASTEXITCODE" } }

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
Remove-Item -Recurse -Force publish, dist -ErrorAction SilentlyContinue

Run cmake -S native/emuhost -B native/emuhost/build
Run cmake --build native/emuhost/build --config Release --parallel 4
# Both programs share one folder and one copy of .NET, so the user needs to install nothing else.
Run dotnet publish src/Ggs.Cli -c Release -r win-x64 --self-contained -o publish
Run dotnet publish src/Ggs.App -c Release -r win-x64 --self-contained -o publish
Copy-Item native/emuhost/build/bin/ggs-emuhost.exe publish

Run dotnet tool restore
# The id is also the folder in %LOCALAPPDATA%. It must not be GGS, which holds the user's compiler and settings.
Run dotnet vpk pack --packId GgsStudio --packTitle GGS --packAuthors 'GGS contributors' --packVersion $version `
  --packDir publish --mainExe Ggs.App.exe --icon src/Ggs.App/Assets/ggs.ico --runtime win-x64 --outputDir dist --noPortable
Get-ChildItem dist
