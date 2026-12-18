[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory)

$ErrorActionPreference = 'Stop'
$directory = (Resolve-Path -LiteralPath $ClientDirectory).Path
foreach ($name in 'Meitou.Core.dll', 'Meitou.Data.dll', 'Meitou.Simulation.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $directory $name))
}

$recipient = [Meitou.Simulation.Items.Inventory]::new(1, 1)
$lot = [Meitou.Simulation.Items.ItemInstance]::new()
$lot.Record = '1515-gamedata.base'
$lot.Width = 1
$lot.Height = 1
$lot.StackLimit = 1
$lot.Quantity = 2
$lot.Section = 'main'

$probe = $recipient.Copy()
$probeItem = $lot.Copy()
if ($probe.Add($probeItem) -or $probe.Items.Count -ne 1 -or $probeItem.Quantity -ne 1 -or
    $recipient.Items.Count -ne 0 -or $lot.Quantity -ne 2) {
    throw 'Expected a failed full-lot insertion to modify only the copy.'
}

$one = $lot.Copy()
$one.Quantity = 1
$extra = $one.Copy()
if (!$recipient.Add($one) -or $recipient.Add($extra) -or
    $recipient.Items.Count -ne 1 -or $recipient.Items[0].Quantity -ne 1) {
    throw 'Expected one unit to fit and the next to be rejected.'
}
Write-Output 'Inventory preflight verified: a failed batch insertion can partially fill the copy without touching the original.'
