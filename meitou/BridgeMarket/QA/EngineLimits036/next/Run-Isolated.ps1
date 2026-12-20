param([string]$Source,[string]$Mode,[string]$ModName,[string]$Prefix,[string]$EndPattern,[string]$ResultName='', [string]$Place='', [int]$Timeout=180)
$ErrorActionPreference='Stop'
$r='D:\Kenshi-Dot-QA-Market036-1219'
if((Get-Content "$r\.bridge-market-qa" -Raw).Trim() -ne 'BRIDGE-MARKET-QA/1'){throw 'QA marker mismatch'}
foreach($p in @($r,"$r\test-game","$r\test-game\data","$r\test-game\mods","$r\client")){if((Get-Item -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'QA linked path'}}
$src=(Resolve-Path -LiteralPath $Source).Path
if(-not $src.StartsWith("$r\",[StringComparison]::OrdinalIgnoreCase) -or -not(Test-Path "$src\quick.save")){throw 'bad source clone'}
if(Get-ChildItem -LiteralPath $src -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }){throw 'source link'}
if($Prefix -notmatch '^[a-z0-9-]+$' -or $ModName -notmatch '^[a-zA-Z0-9]+$' -or ($ResultName -and $ResultName -notmatch '^Bridge-QA-[a-zA-Z0-9-]+$')){throw 'unsafe arguments'}
if(Get-Process -Name 'Kenshi_x64','Kenshi','MeitouClient' -ErrorAction SilentlyContinue){throw 'existing game active'}
$original="$env:LOCALAPPDATA\Meitou\save\autosave2\quick.save"
$before=(Get-FileHash -LiteralPath $original).Hash
$run="$r\$Prefix";if(Test-Path -LiteralPath $run){throw 'fresh folders required'}
$control="$run\control";$profile="$run\profile";$save="$profile\save\Bridge-QA-Limits"
New-Item -ItemType Directory -Path "$profile\save",$control | Out-Null
Copy-Item -LiteralPath $src -Destination $save -Recurse
if((Get-FileHash "$src\quick.save").Hash -ne (Get-FileHash "$save\quick.save").Hash){throw 'copy hash differs'}
"$ModName.mod" | Set-Content -LiteralPath "$run\mods.cfg" -Encoding ASCII
Get-ChildItem Env: | Where-Object { $_.Name -match '^(MEITOU_|KENSHI_|LEB_LIMIT_)' } | ForEach-Object { [Environment]::SetEnvironmentVariable($_.Name,$null,'Process') }
$env:KENSHI_PATH="$r\test-game";$env:MEITOU_DATA_DIR=$profile;$env:LEB_LIMIT_MODE=$Mode;$env:LEB_LIMIT_SAVE=$save
$out="$run\stdout.log";$err="$run\stderr.log"
function Send([string]$line){ Set-Content -LiteralPath "$control\send.tmp" $line -Encoding ASCII; Move-Item -LiteralPath "$control\send.tmp" -Destination "$control\cmd" -Force }
function WaitId([int]$id){$t=(Get-Date).AddSeconds(30);while((Get-Date) -lt $t){if(Test-Path "$control\out"){$q=Get-Content "$control\out" | Where-Object {$_ -match ('"id":'+$id+',') } | Select-Object -Last 1;if($q){$o=$q|ConvertFrom-Json;if(!$o.ok){throw "command error $q"};return $q}};Start-Sleep -Milliseconds 250};throw "no reply $id"}
$sw=[Diagnostics.Stopwatch]::StartNew()
$proc=Start-Process -FilePath "$r\client\MeitouClient.exe" -ArgumentList @('--no-gpu','--low-end','--no-audio','--no-steam-online','--action-log','off','--mods-cfg',"$run\mods.cfg",'--control-dir',$control,'--load',$save) -WorkingDirectory "$r\client" -RedirectStandardOutput $out -RedirectStandardError $err -WindowStyle Hidden -PassThru
try{
 $deadline=(Get-Date).AddSeconds($Timeout)
 while(-not (Select-String -Path $out -Pattern 'world ready' -Quiet) -and (Get-Date) -lt $deadline){$proc.Refresh();if($proc.HasExited){throw "client exited $($proc.ExitCode)"};Start-Sleep -Milliseconds 300}
 "WORLD_READY_SEC=$($sw.Elapsed.TotalSeconds)"
 if($Place){Send '10 select --squad';WaitId 10;Send "11 tp $Place";WaitId 11}
 Send '12 speed 5';WaitId 12
 $matched=$false
 while((Get-Date) -lt $deadline){if(Select-String -Path $out -Pattern $EndPattern -Quiet){$matched=$true;break};$proc.Refresh();if($proc.HasExited){break};Start-Sleep -Milliseconds 300}
 "END_MATCH=$matched SECONDS=$($sw.Elapsed.TotalSeconds)"
 if($matched -and $ResultName){Send "51 quicksave $ResultName";WaitId 51;$saveDeadline=(Get-Date).AddSeconds(20);while((Get-Date) -lt $saveDeadline -and -not(Test-Path "$profile\save\$ResultName\quick.save")){Start-Sleep -Milliseconds 250};if(-not(Test-Path "$profile\save\$ResultName\quick.save")){throw 'save not written'};Start-Sleep -Seconds 2}
}finally{
 $proc.Refresh();if(-not $proc.HasExited){Send '90 quit'; if(-not $proc.WaitForExit(10000)){$proc.Kill();$proc.WaitForExit()}}
 if((Get-FileHash -LiteralPath $original).Hash -ne $before){throw 'original hash differs'}
 'ORIGINAL_UNCHANGED'
 Select-String -Path $out,$err -Pattern 'LIMIT_|QANEXT_|Exception|mods .*loaded|world ready|save .*day|focus |no-gpu.*simulation ticks' | Select-Object -Last 40 | ForEach-Object Line
}
