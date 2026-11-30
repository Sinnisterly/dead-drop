# Builds out\version.dll with the C# payload inside it, plus both PDBs.
# GamePath is the folder with Duckov.exe. Without it, the one in DeadDrop.csproj is used.
param([string]$GamePath, [string]$Config = 'Release')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$options = @('-c', $Config, '-nologo', '-v', 'q')
if ($GamePath) { $options += "-p:GamePath=$($GamePath.TrimEnd('\'))" }
dotnet build "$root\src\DeadDrop\DeadDrop.csproj" @options
if ($LASTEXITCODE) { throw 'C# build failed' }
$payload = "$root\src\DeadDrop\bin\$Config\net472"

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw 'Visual Studio was not found. See the README for what to install.' }
$needed = 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', 'Microsoft.VisualStudio.Component.VC.CMake.Project'
$vs = & $vswhere -latest -products * -requires $needed -property installationPath
if (-not $vs) { throw 'The C++ and CMake tools were not found. See the README for what to install.' }
$cmake = "$vs\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"

# version.pdb saves the folders it was built in, and the temp folder. Both would include your Windows
# username, so the loader is built in a folder outside your user folder, which is deleted afterward.
$work = Join-Path $env:ProgramData "DeadDrop-$([guid]::NewGuid().ToString('N'))"
$temp, $tmp = $env:TEMP, $env:TMP
try {
    New-Item -ItemType Directory "$work\loader", "$work\temp" | Out-Null
    Copy-Item "$root\loader\*" "$work\loader" -Exclude payload.bin
    Copy-Item "$payload\DeadDrop.dll" "$work\loader\payload.bin"
    $env:TEMP = $env:TMP = "$work\temp"

    & $cmake -S "$work\loader" -B "$work\build" -A x64 | Out-Null
    if ($LASTEXITCODE) { throw 'CMake configure failed' }
    & $cmake --build "$work\build" --config $Config
    if ($LASTEXITCODE) { throw 'Native build failed' }

    $out = New-Item -ItemType Directory -Force "$root\out"
    Copy-Item "$work\build\$Config\version.dll", "$work\build\$Config\version.pdb", "$payload\DeadDrop.pdb" $out -Force
}
finally {
    $env:TEMP, $env:TMP = $temp, $tmp
    if (Test-Path $work) { Remove-Item $work -Recurse -Force -ErrorAction Continue }
}
Get-ChildItem $out | Format-Table Name, Length, LastWriteTime
