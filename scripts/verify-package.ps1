#requires -Version 7.0
# Compare the release archive to the local publish output without extracting or running it.
param([string]$ArtifactRoot, [switch]$RequireSignature)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    if (!$ArtifactRoot) { $ArtifactRoot = Join-Path $PWD 'artifacts' }
    $version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
    if ($version -cnotmatch '^\d+\.\d+\.\d+$') { throw 'Invalid stable version' }
    $name = "Win11SetupKit-v$version-win-x64"
    $dir = Join-Path $ArtifactRoot $name
    $zip = "$dir.zip"
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksum = Get-Content -LiteralPath "$zip.sha256" -Raw
    if ($checksum -cnotmatch ('\A' + [regex]::Escape("$hash  $name.zip") + '(?:\r?\n)?\z')) {
        throw 'ZIP digest or checksum filename mismatch'
    }

    $exe = Get-Item -LiteralPath (Join-Path $dir 'Win11SetupKit.exe')
    if ($exe.VersionInfo.FileVersion -cne "$version.0") { throw 'EXE version mismatch' }
    $stream = $exe.OpenRead()
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            if ($pe.PEHeaders.CoffHeader.Machine.ToString() -ne 'Amd64') { throw 'Expected x64 executable' }
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
    $signature = Get-AuthenticodeSignature -LiteralPath $exe.FullName
    if ($signature.Status -notin 'NotSigned','Valid') { throw "Invalid Authenticode signature ($($signature.Status))" }
    if ($RequireSignature -and ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate)) {
        throw 'Expected a valid, time-stamped Authenticode signature'
    }

    $expected = @{
        'Win11SetupKit.exe' = $exe.FullName
        'LICENSE' = 'LICENSE'
        'ROADMAP.md' = 'ROADMAP.md'
        'COMPATIBILITY.md' = 'docs/COMPATIBILITY.md'
    }
    foreach ($notice in @(
        'communitytoolkit.mvvm-License.md', 'communitytoolkit.mvvm-ThirdPartyNotices.txt',
        'microsoft.netcore.app.runtime.win-x64-LICENSE.TXT', 'microsoft.netcore.app.runtime.win-x64-THIRD-PARTY-NOTICES.TXT',
        'microsoft.windowsdesktop.app.runtime.win-x64-LICENSE'
    )) {
        $expected["ThirdParty/$notice"] = Join-Path $dir "ThirdParty/$notice"
    }
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($entry in $archive.Entries) {
            $key = $entry.FullName
            if ($key -cnotin $expected.Keys -or $entry.Length -eq 0) { throw "Unexpected, duplicate or empty ZIP entry: $key" }
            $content = $entry.Open()
            try {
                if ((Get-FileHash -InputStream $content).Hash -ne (Get-FileHash -LiteralPath $expected[$key]).Hash) {
                    throw "Content mismatch: $key"
                }
            } finally { $content.Dispose() }
            $expected.Remove($key)
        }
        if ($expected.Count) { throw "Missing ZIP entries: $($expected.Keys -join ', ')" }
    } finally { $archive.Dispose() }
    Write-Output "Verified $name, SHA-256, archive contents, x64 PE and file version. Authenticode = $($signature.Status)"
} finally { Pop-Location }
