param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version='1.0.1')
$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
$directory=Join-Path $projectRoot ('artifacts\portable-verification-'+$Version+'-'+[guid]::NewGuid().ToString('N'))
$zip=Join-Path $projectRoot ('artifacts\releases\v'+$Version+'\LeadDesk-v'+$Version+'-Windows-x64.zip')
Expand-Archive -LiteralPath $zip -DestinationPath $directory
$base=Join-Path $directory 'LeadDesk-Windows-x64'
$runtime=Join-Path $base 'runtime\dotnet.exe';$dll=Join-Path $base 'app\server\LeadDesk.dll';$data=Join-Path $directory 'isolated-user'
$env:DOTNET_ROOT=Join-Path $base 'runtime';$env:DOTNET_MULTILEVEL_LOOKUP='0';$env:PATH=Join-Path $env:WINDIR 'System32'
if(& $runtime --list-sdks){throw 'Unexpected SDK in the release'}
$p=Start-Process $runtime -ArgumentList @(('"'+$dll+'"'),'--Desktop:NoBrowser=true','--Desktop:HttpPort=5097','--Desktop:HttpsPort=7446','--DataDirectory',('"'+$data+'"'),'--Database:ConnectionString',('"Data Source='+$data+'\workspace.db"')) -WorkingDirectory $directory -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $directory 'server.log') -RedirectStandardError (Join-Path $directory 'error.log')
try {
 $ready=$false;for($i=0;$i -lt 40;$i++){try{if((Invoke-RestMethod http://127.0.0.1:5097/api/health -TimeoutSec 1).status -eq 'ok'){$ready=$true;break}}catch{};if($p.HasExited){throw 'Portable server exited'};Start-Sleep -Milliseconds 250}
 if(-not $ready){throw 'Portable app did not become ready'}
 if((Invoke-RestMethod http://127.0.0.1:5097/api/leads).Count -ne 0){throw 'Release workspace was not empty'}
 if((Invoke-RestMethod http://127.0.0.1:5097/api/categories).Count -ne 65){throw 'Service catalogue incomplete'}
 $lead=Invoke-RestMethod http://127.0.0.1:5097/api/leads -Method Post -Headers @{'X-Lead-Desk'='1'} -ContentType application/json -Body '{"name":"Portable verification person","title":"Founder","company":"Test company","categoryId":"general"}'
 if(-not $lead.id -or (Invoke-RestMethod http://127.0.0.1:5097/api/leads).Count -ne 1){throw 'Save/read failed'}
 if((Invoke-WebRequest http://127.0.0.1:5097/api/export).Content -notmatch 'Portable verification person'){throw 'CSV export failed'}
 if((Invoke-RestMethod https://localhost:7446/api/health -SkipCertificateCheck).status -ne 'ok'){throw 'HTTPS health failed'}
 if((Invoke-RestMethod https://localhost:7446/api/personal/linkedin/app -SkipCertificateCheck).callback -ne 'https://localhost:7446/auth/personal/linkedin/callback'){throw 'OAuth callback wrong'}
 $result=[pscustomobject]@{version=$Version;emptyWorkspace=$true;services=65;saveAndRead=$true;csvExport=$true;httpsHealth='ok';callbackCorrect=$true;installedSdkRequired=$false;certificateTrustInstalled=$false}
 $result | ConvertTo-Json -Compress
 $result | ConvertTo-Json | Set-Content (Join-Path (Split-Path -Parent $zip) 'verification.json')
}finally{
 & $runtime $dll --Desktop:Command=stop --DataDirectory $data
 if(-not $p.HasExited){$p.WaitForExit(10000) | Out-Null}
 if(-not $p.HasExited){throw 'Portable stop command failed'}
}
