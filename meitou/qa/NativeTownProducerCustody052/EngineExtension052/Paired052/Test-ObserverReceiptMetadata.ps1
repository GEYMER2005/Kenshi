[CmdletBinding()]
param([Parameter(Mandatory)][string]$WithoutReceipt,[Parameter(Mandatory)][string]$ReceiptV2,
      [Parameter(Mandatory)][string]$ReceiptV3)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot ObserverReceiptMetadata.ps1)
function Check($path,$startup,$expected){
    $actual=$true
    try{Assert-DrySpectatorObserverMetadata -Path $path -Startup:$startup}catch{$actual=$false}
    if($actual -ne $expected){throw "Wrong metadata compatibility for $path, startup=$startup"}
}
Check $WithoutReceipt $false $false
Check $WithoutReceipt $true $false
Check $ReceiptV2 $false $true
Check $ReceiptV2 $true $false
Check $ReceiptV3 $false $true
Check $ReceiptV3 $true $true
'Actual observer DLL metadata checks passed without assembly load or client.'
