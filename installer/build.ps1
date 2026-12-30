# Makes the installer and the portable version in the "release" folder. Needs the .NET 10 SDK and Inno Setup 6.3 or newer.
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$Iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    [string]$Output = (Join-Path $PSScriptRoot '..\release')
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\IconOrganizer'
$Output = [IO.Path]::GetFullPath($Output)
$app = Join-Path $Output 'app'
$portable = Join-Path $Output 'portable'
if (-not (Test-Path $Iscc)) { throw "Inno Setup isn't at $Iscc. Pass its place with -Iscc." }
foreach ($folder in $app, $portable) { if (Test-Path $folder) { Remove-Item $folder -Recurse -Force } }

# Both bring .NET along, so nothing else has to be installed.
$common = '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', "-p:Version=$Version", '-p:DebugType=none', '--nologo', '-v', 'q'
dotnet publish $project @common -p:PublishReadyToRun=true -o $app
if ($LASTEXITCODE) { throw 'Publishing failed' }
dotnet publish $project @common -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $portable
if ($LASTEXITCODE) { throw 'Publishing the portable version failed' }

& $Iscc /Qp "/DVersion=$Version" "/DSource=$app" "/DOutput=$Output" (Join-Path $PSScriptRoot 'setup.iss')
if ($LASTEXITCODE) { throw 'Making the installer failed' }
Copy-Item (Join-Path $portable 'JustAnotherIconOrganizer.exe') (Join-Path $Output "JustAnotherIconOrganizer-$Version-portable.exe") -Force

$files = Get-ChildItem $Output -Filter "JustAnotherIconOrganizer-$Version-*.exe"
$files | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)" } | Set-Content (Join-Path $Output 'SHA256SUMS.txt')
$files | Select-Object Name, @{ n = 'MB'; e = { [Math]::Round($_.Length / 1MB, 1) } }
