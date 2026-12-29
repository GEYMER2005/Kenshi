$ErrorActionPreference='Stop';. (Join-Path $PSScriptRoot 'WarehouseRouteEvidence.ps1');. (Join-Path $PSScriptRoot 'WarehouseRouteArmLoop.ps1')
$path=Join-Path 'D:\Kenshi-LEB-Test' ('WarehouseRouteLoopMock-'+[Guid]::NewGuid().ToString('N')+'.txt')
try{
    foreach($pass in $true,$false){
        [IO.File]::WriteAllText($path,"WAREHOUSE_ROUTE052 BEGIN {`"Tick`":1000}`n");$script:calls=[Collections.Generic.List[string]]::new()
        $done=Invoke-WarehouseRouteProspectiveLoop -LogPath $path -RawNativeCut 1001 -WallSeconds 3 -Ask {param($cmd);$script:calls.Add($cmd);if($cmd -ceq 'step 1'){[IO.File]::AppendAllText($path,"WAREHOUSE_ROUTE052 END {`"Tick`":1001,`"pass`":"+$pass.ToString().ToLowerInvariant()+"}`n")};@{tick=1002L;paused=$true}}
        if($done.pass -ne $pass -or ($script:calls -join ',') -cne 'step 1,observe --radius 1800'){throw 'Prospective native terminal issued extra step'}
    }
    foreach($bad in 'WAREHOUSE_ROUTE052 UNEXPECTED {"Tick":1000}','WAREHOUSE_ROUTE052 BEGIN {"Tick":1001}','WAREHOUSE_ROUTE052 BEGIN {"Tick":1000'){
        [IO.File]::WriteAllText($path,$bad+"`n");$denied=$false;try{Invoke-WarehouseRouteProspectiveLoop -LogPath $path -RawNativeCut 1001 -WallSeconds 3 -Ask {throw 'No native action allowed'}|Out-Null}catch{$denied=$_.Exception.Message -cne 'No native action allowed'};if(!$denied){throw 'Invalid native prefix advanced prospective phase'}
    }
}finally{Remove-Item -LiteralPath $path -Force}
'PASS prospective phase cursor native one-step boundary and strict invalid-prefix refusal mocks'
