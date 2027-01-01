#requires -Version 7.0
# One entry point for local validation and GitHub Actions. Never publishes a release.
param([string]$Tag)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
    if ($version -cnotmatch '^\d+\.\d+\.\d+$') { throw 'Invalid stable version' }
    if ($Tag -and $Tag -cne "v$version") { throw "Tag must match v$version" }
    $manifest = [xml](Get-Content src/SetupKit.App/app.manifest -Raw)
    if ($manifest.assembly.assemblyIdentity.version -cne "$version.0") { throw 'Manifest version mismatch' }
    $first = Select-String -LiteralPath ROADMAP.md -Pattern '^## v(\S+)' | Select-Object -First 1
    if (!$first -or $first.Matches[0].Groups[1].Value -cne $version) { throw 'ROADMAP version mismatch' }
    foreach ($document in 'README.md','README.en.md','CONTRIBUTING.md','ROADMAP.md','docs/COMPATIBILITY.md','docs/RELEASE.md') {
        $item = Get-Item -LiteralPath $document
        foreach ($link in [regex]::Matches((Get-Content -LiteralPath $document -Raw), '\]\(([^)#]+)(?:#[^)]*)?\)')) {
            $target = $link.Groups[1].Value
            if ($target -match '^https?://') { continue }
            if (!(Test-Path -LiteralPath (Join-Path $item.DirectoryName $target))) { throw "Broken link in $document -> $target" }
        }
    }
    dotnet build Win11SetupKit.slnx -c Release -warnaserror
    if ($LASTEXITCODE) { throw 'Build failed' }
    dotnet test tests/SetupKit.Tests -c Release --no-build
    if ($LASTEXITCODE) { throw 'Unit tests failed' }
    $out = New-Item -ItemType Directory -Path artifacts -Force
    dotnet run --project tests/SetupKit.Smoke -c Release --no-build -- $out.FullName
    if ($LASTEXITCODE) { throw 'Normal UI checks failed' }
    dotnet run --project tests/SetupKit.Smoke -c Release --no-build -- $out.FullName --driver-validation
    if ($LASTEXITCODE) { throw 'Driver validation UI checks failed' }
    & "$PSScriptRoot/package.ps1"
} finally { Pop-Location }
