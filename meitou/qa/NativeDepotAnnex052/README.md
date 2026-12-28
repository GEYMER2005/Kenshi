# V3 authored depot annex: cold empty grid and native navigation

Build with `Build-Package.ps1 -ClientDirectory <versions/0.52.0>
-Dotnet <established .NET 11 SDK> -NewPackageRoot
<new %LOCALAPPDATA%/Kenshi-DepotAnnex052-Package-*>`. Stage only the V3
`LEBAuthoredDepot052QA.mod` and `LEBDepotAnnex052QA.mod` in a fresh isolated
vanilla shell and profile. Set `LEB052_DEPOT_ANNEX_QA=read`,
`KENSHI_PATH=<isolated shell>`, and
`MEITOU_DATA_DIR=%LOCALAPPDATA%/Kenshi-DepotAnnex052-Run-*/profile`.

1. New virgin headless game, sole native player observer
   `1533661-rebirth.mod` (Citizen Empire start). Stage the observer only on
   a confirmed outdoor approach, not the plot center/roof. Proposed first
   probe X/Z `55400,-94710` is a candidate, not an accepted position until
   it resolves as true outdoor walkable ground. No items or town data may
   be staged. Save As once to `Bridge-QA-DepotAnnex052`, cleanly exit.
2. Cold load that exact virgin slot with the same two mods, no manual
   inventory, settlement or owner actions. Advance bounded ticks.
   `ANNEX052_EMPTY` means the exact authored empty native grid matches the
   disk parent/owner/layout, no residential, home or trader stock references.
   Empty or absent group sidecar is allowed only for this empty phase.
3. `ANNEX052_EMPTY_NAV` independently proves native zone nav resolves an
   exterior point to the exact annex interior contact, endpoint within 1
   unit and within strict deposit distance/height of the same fixture.
   It logs real native door key, motion and unlocked state. Route results
   alone are not player movement or cargo evidence. The observer never
   issues a door command or opens anything. If operator tests normal
   movement, require real exterior→door→on-surface interior contact from
   observed actual XYZ; do not score debug placement as native traversal.
4. `ANNEX052_END pass=True` additionally requires the same QA observer at
   an on-surface position with exact native interior alias and legal
   contact range. Exit not saving in cold; independently hash the slot
   and copy before/after. No stock, payments, rights or logistics are
   tested or conferred.
