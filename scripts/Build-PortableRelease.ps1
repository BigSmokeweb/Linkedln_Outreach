param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version='1.0.0')
$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
$toolsRoot=Join-Path (Split-Path -Parent $projectRoot) '.tools'
$sdkRoot=Join-Path $toolsRoot 'dotnet'
$sdk=Join-Path $sdkRoot 'dotnet.exe'
$env:DOTNET_CLI_HOME=Join-Path $toolsRoot 'dotnet-home'
$env:NUGET_PACKAGES=Join-Path $toolsRoot 'nuget'
if(-not(Test-Path -LiteralPath $sdk)){throw 'Run scripts\Setup.ps1 before building the release.'}
$stage=Join-Path $projectRoot ('artifacts\releases\v'+$Version+'\LeadDesk-Windows-x64')
if(Test-Path -LiteralPath $stage){throw 'The staging folder already exists. Choose a new release version or move the reviewed previous staging folder aside.'}
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Push-Location $projectRoot
try {
 npm.cmd --prefix client run build
 if($LASTEXITCODE){throw 'Frontend build failed.'}
 & $sdk publish server/LeadDesk.csproj -c Release --self-contained false -o (Join-Path $stage 'app\server') /p:UseAppHost=false /p:PortableRelease=true --ignore-failed-sources
 if($LASTEXITCODE){throw 'Backend publish failed.'}
 New-Item -ItemType Directory -Force -Path (Join-Path $stage 'app\client') | Out-Null
 Copy-Item -LiteralPath client/dist -Destination (Join-Path $stage 'app\client\dist') -Recurse
 Copy-Item -LiteralPath extension -Destination (Join-Path $stage 'extension') -Recurse
 Get-ChildItem -LiteralPath (Join-Path $stage 'extension') -Filter '*.test.mjs' | Remove-Item
 $runtime=Join-Path $stage 'runtime'
 New-Item -ItemType Directory -Force -Path $runtime,(Join-Path $runtime 'host\fxr'),(Join-Path $runtime 'shared\Microsoft.NETCore.App'),(Join-Path $runtime 'shared\Microsoft.AspNetCore.App') | Out-Null
 Copy-Item -LiteralPath (Join-Path $sdkRoot 'dotnet.exe') -Destination $runtime
 foreach($framework in @('Microsoft.NETCore.App','Microsoft.AspNetCore.App')){
   $installed=Get-ChildItem -LiteralPath (Join-Path $sdkRoot ('shared\'+$framework)) -Directory | Where-Object {$_.Name -match '^10\.'} | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
   if(-not $installed){throw ('Missing runtime '+$framework)}
   Copy-Item -LiteralPath $installed.FullName -Destination (Join-Path $runtime ('shared\'+$framework+'\'+$installed.Name)) -Recurse
 }
 $fxr=Get-ChildItem -LiteralPath (Join-Path $sdkRoot 'host\fxr') -Directory | Where-Object {$_.Name -match '^10\.'} | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
 Copy-Item -LiteralPath $fxr.FullName -Destination (Join-Path $runtime ('host\fxr\'+$fxr.Name)) -Recurse
 foreach($name in @('LICENSE.txt','ThirdPartyNotices.txt')){if(Test-Path -LiteralPath (Join-Path $sdkRoot $name)){Copy-Item -LiteralPath (Join-Path $sdkRoot $name) -Destination $runtime}}
 # Never ship machine-specific settings, test fixtures, keys or data from the developer computer.
 $local=Join-Path $stage 'app\server\appsettings.Local.json'
 if(Test-Path -LiteralPath $local){Remove-Item -LiteralPath $local}
 Get-ChildItem -LiteralPath (Join-Path $stage 'app\server') -Filter '*.pdb' -File | Remove-Item
 node (Join-Path $PSScriptRoot 'Generate-ReleaseNotices.mjs') (Join-Path $projectRoot 'server\obj\project.assets.json') (Join-Path $toolsRoot 'nuget') (Join-Path $stage 'THIRD-PARTY-NOTICES.txt')
 if($LASTEXITCODE){throw 'Could not generate dependency notices.'}
 if(Get-ChildItem -LiteralPath (Join-Path $stage 'app\server') -Filter '*MySql*'){throw 'Unexpected server-only MySQL provider in portable build.'}
 $publishedConfig=Join-Path $stage 'app\server\appsettings.json'
 '{"Database":{"Provider":"Sqlite","ConnectionString":"Data Source=.data/workspace.db"},"AllowedHosts":"localhost;127.0.0.1","Gemini":{"Model":"gemini-3.1-flash-lite"},"Logging":{"LogLevel":{"Default":"Information","Microsoft.AspNetCore":"Warning","Microsoft.EntityFrameworkCore.Database.Command":"Warning"}}}' | Set-Content -LiteralPath $publishedConfig -Encoding UTF8
 '{"edition":"windows-portable","version":"'+$Version+'"}' | Set-Content -LiteralPath (Join-Path $stage 'app\server\portable.json') -Encoding UTF8
 Get-ChildItem -LiteralPath (Join-Path $projectRoot 'release\windows') -File | Copy-Item -Destination $stage
 $forbidden=Get-ChildItem -LiteralPath $stage -Recurse -File | Where-Object {$_.Name -match '\.db(?:-|$)|\.pfx$|^key-.*\.xml$|^appsettings\.Local\.json$|^\.env'}
 if($forbidden){throw 'Release contains machine-specific data or credentials.'}
 $zip=Join-Path (Split-Path -Parent $stage) ('LeadDesk-v'+$Version+'-Windows-x64.zip')
 Compress-Archive -LiteralPath $stage -DestinationPath $zip -CompressionLevel Optimal
 (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+(Split-Path -Leaf $zip) | Set-Content -LiteralPath (Join-Path (Split-Path -Parent $stage) 'SHA256SUMS.txt') -Encoding ascii
 Write-Output $zip
} finally {Pop-Location}
