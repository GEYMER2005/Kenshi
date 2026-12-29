# Sibling-only vocabulary extension. The ordinary paired readers are left unchanged.
function Convert-WarehouseMarkerReader([string]$Source,[ValidateSet('TwoLotArmLoop.ps1','TwoLotEvidence.ps1')][string]$Name){
    function Once([string]$s,[string]$old,[string]$new){if([regex]::Matches($s,[regex]::Escape($old)).Count -ne 1){throw "Unexpected warehouse parser splice: $Name / $old"};$s.Replace($old,$new)}
    $before='DRY2_052 (?<kind>[A-Z]+) (?<json>\{.*\})\s*$'
    $after='DRY2_052 (?<kind>[A-Z]+|WAREHOUSE_(?:ABSENCE|REGISTER|GRID|OUTPUT|CONTROL)) (?<json>\{.*\})\s*$'
    $Source=Once $Source $before $after
    if($Name -ceq 'TwoLotEvidence.ps1'){
        # Every admitted warehouse marker still participates in native clock/mode checks above.
        # Only the existing raw-lot sequence excludes the separately checked five-name vocabulary.
        $Source=Once $Source '$last=$d.Tick;$rows.Add(@{Kind=$kind;D=$d})' '$last=$d.Tick;if($kind -cnotin @(''WAREHOUSE_ABSENCE'',''WAREHOUSE_REGISTER'',''WAREHOUSE_GRID'',''WAREHOUSE_OUTPUT'',''WAREHOUSE_CONTROL'')){$rows.Add(@{Kind=$kind;D=$d})}'
    }
    $Source
}
