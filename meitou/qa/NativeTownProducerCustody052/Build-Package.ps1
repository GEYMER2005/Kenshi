[CmdletBinding()]
param([Parameter(Mandatory)][string]$Dotnet,
      [Parameter(Mandatory)][string]$Package)
$ErrorActionPreference='Stop'
$lab='D:\Kenshi-LEB-Test'
$Package=[IO.Path]::GetFullPath($Package)
if((Split-Path -Parent $Package) -ine $lab -or (Split-Path -Leaf $Package) -cnotmatch '^TownCustody052-Package-[0-9]{8}-[0-9]{9}$' -or
   (Get-Item -LiteralPath $lab).Attributes -band [IO.FileAttributes]::ReparsePoint -or (Test-Path -LiteralPath $Package)){
    throw 'Select a new physical D TownCustody052-Package-yyyyMMdd-HHmmssfff.'
}
$client=Join-Path $lab 'client\0.52.0'
if(@($lab,$(Join-Path $lab 'client'),$client|Where-Object {(Get-Item -LiteralPath $_).Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){
    throw 'D assembly references cannot be redirected.'
}
$mod=Join-Path $Package 'LEBTownProducerCustody052QA'
$null=New-Item -ItemType Directory -Path $mod
& $Dotnet build (Join-Path $PSScriptRoot 'LebNativeTownProducerCustody052.csproj') -c Release "-p:MeitouClientDirectory=$client"
if($LASTEXITCODE){throw 'Portal witness compile failed.'}
$dll='LebNativeTownProducerCustody052.dll'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "bin\Release\net11.0\$dll") -Destination $mod
$enc=[Text.UTF8Encoding]::new($false)
$manifest='{"id":"leb-native-town-producer-custody-052-qa","apiVersion":11,"gameVersion":"0.52.0","version":"0.1.0","entry":"LivingEconomyBridge.Qa.TownCustody.NativeTownProducerCustody052","assemblies":["LebNativeTownProducerCustody052.dll"]}'
[IO.File]::WriteAllText((Join-Path $mod 'meitou.json'),$manifest,$enc)
$w=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $mod 'LEBTownProducerCustody052QA.mod'),[IO.FileMode]::CreateNew))
try{
    $w.Write([int]16);$w.Write([int]1)
    foreach($a in 'GEYMER2005','D-only read-only native town producer custody QA observer','',''){
        $b=$enc.GetBytes($a);$w.Write([int]$b.Length);$w.Write($b)
    }
    $w.Write([int]1);$w.Write([int]0)
}finally{$w.Dispose()}
$result=[ordered]@{}
foreach($name in $dll,'meitou.json','LEBTownProducerCustody052QA.mod'){
    $result[$name]=(Get-FileHash -LiteralPath (Join-Path $mod $name)).Hash
}
$json=$result|ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $Package 'FINGERPRINTS.json'),$json,$enc)
$json
