#requires -Version 7.0
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $version=([xml](Get-Content -Raw Directory.Build.props)).Project.PropertyGroup.Version
    if ($version -cnotmatch '^\d+\.\d+\.\d+$') { throw 'Invalid stable version' }
    $name="Win11SetupKit-v$version-win-x64"
    $out=Join-Path $PWD "artifacts/$name"
    dotnet publish src/SetupKit.App -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $out
    if($LASTEXITCODE){throw 'Publish failed'}

    $assets=Get-Content src/SetupKit.App/obj/project.assets.json -Raw | ConvertFrom-Json -AsHashtable
    $cache=($assets.packageFolders.Keys | Select-Object -First 1)
    $notices=Join-Path $out 'ThirdParty'
    New-Item -ItemType Directory -Force -Path $notices | Out-Null
    foreach($id in 'communitytoolkit.mvvm','microsoft.netcore.app.runtime.win-x64','microsoft.windowsdesktop.app.runtime.win-x64'){
        $key=$assets.libraries.Keys | Where-Object {$_ -like "$id/*"} | Select-Object -First 1
        if(!$key){
            $runtime=$assets.project.frameworks.Values.downloadDependencies | Where-Object {$_.name -eq $id} | Select-Object -First 1
            $runtimeVersion=([regex]::Match($runtime.version,'\d+\.\d+\.\d+')).Value
            if(!$runtimeVersion){throw "Version not found for $id"}
            $key="$id/$runtimeVersion"
        }
        $folder=Join-Path $cache $key.ToLowerInvariant()
        $files=Get-ChildItem -LiteralPath $folder -File | Where-Object Name -Match '^(LICENSE|Third.?Party.?Notices)'
        if(!$files){throw "Missing notices for $id"}
        foreach($file in $files){Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $notices "$id-$($file.Name)") -Force}
    }
    Copy-Item -LiteralPath LICENSE,ROADMAP.md -Destination $out -Force
    $zip=Join-Path $PWD "artifacts/$name.zip"
    Copy-Item -LiteralPath docs/COMPATIBILITY.md -Destination $out -Force
    $items='Win11SetupKit.exe','LICENSE','ROADMAP.md','COMPATIBILITY.md','ThirdParty' | ForEach-Object {Join-Path $out $_}
    Compress-Archive -LiteralPath $items -DestinationPath $zip -Force
    $hash=(Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
    "$hash  $name.zip" | Set-Content -Encoding ascii -LiteralPath "$zip.sha256"
    & "$PSScriptRoot/verify-package.ps1"
    Write-Output "$zip  $hash"
}
finally { Pop-Location }
