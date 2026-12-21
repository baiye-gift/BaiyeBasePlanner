param(
    [string]$Dotnet = 'dotnet',
    [string]$GameManaged = 'D:\steam\steamapps\common\OxygenNotIncluded\OxygenNotIncluded_Data\Managed'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& $Dotnet build (Join-Path $root 'BaiyeBasePlanner.csproj') -c Release "-p:GameManaged=$GameManaged" -v:q -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

$stage = Join-Path $root 'dist/package/BaiyeBasePlanner'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$names = @('BaiyeBasePlanner.dll', 'mod.yaml', 'mod_info.yaml', 'README.md')
Copy-Item -LiteralPath (Join-Path $root 'bin/Release/netstandard2.1/BaiyeBasePlanner.dll') -Destination $stage
foreach ($name in $names | Where-Object { $_ -ne 'BaiyeBasePlanner.dll' }) {
    Copy-Item -LiteralPath (Join-Path $root $name) -Destination $stage
}
$version = (Select-String -LiteralPath (Join-Path $root 'mod_info.yaml') -Pattern '^version: (\d+\.\d+\.\d+)$').Matches.Groups[1].Value
if ([string]::IsNullOrEmpty($version)) { throw 'Missing package version.' }
$zip = Join-Path $root "dist/BaiyeBasePlanner-$version.zip"
Compress-Archive -LiteralPath $stage -DestinationPath $zip -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $entries = @($archive.Entries | Where-Object Name)
    if ($entries.Count -ne $names.Count) { throw 'Unexpected package contents.' }
    foreach ($name in $names) {
        $entry = $entries | Where-Object { $_.FullName.Replace('\', '/') -eq "BaiyeBasePlanner/$name" }
        if ($null -eq $entry) { throw "Missing $name." }
        $stream = $entry.Open()
        try {
            $archivedHash = (Get-FileHash -InputStream $stream).Hash
            $stagedHash = (Get-FileHash -LiteralPath (Join-Path $stage $name)).Hash
            if ($archivedHash -ne $stagedHash) { throw "Hash mismatch for $name." }
        } finally {
            $stream.Dispose()
        }
    }
} finally {
    $archive.Dispose()
}
Write-Output "Package: $zip"
Write-Output "SHA256: $((Get-FileHash -LiteralPath $zip).Hash)"
