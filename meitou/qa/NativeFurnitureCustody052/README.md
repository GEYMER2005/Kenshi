# Read-only native furniture persistence comparison, Meitou 0.52

This probe only compares two **existing residential furniture grids** after a
cold load. It grants no right to enter buildings, take or deposit items,
designate a residence as a depot, or use resident property commercially.
It never calls `TownWork`, `Ensure`, `PutItems`, `ContainerSave.Read`, any trade
or movement command, or any save function. It never writes the game or disk.
`ContainerSave.Write(grid)` is the native **read-only serialization to a string**;
the probe compares that string's structured entries with the original disk state.

## Exact specimen

- Vanilla Sho-Battai town `155-rebirth-INGAME`, zone `43.11`.
- Target parent `31-Newwworld-INGAME`, separate control parent
  `29-Newwworld-INGAME`; both `4092-TwoStorey.mod`, native Small Shacks.
- Parent `GamestateBuilding` states end with `-S23` and specify
  `owner faction ID = defaultEmpireFactionSID`, `interior layout name =
  Residential Small`. Each has its own existing native `meitou container 3`
  JSON. The primary specimen includes native cactus rum `1015-gamedata.base`.
- Confirmed exact disk donors (read-only):
  `%LOCALAPPDATA%\Kenshi-Freight052-Run-20261228-025326061\profile\save\Bridge-QA-Freight052`
  and independently
  `%LOCALAPPDATA%\Kenshi-CivicProduction052-Run-20261228-025546447\profile\save\Bridge-QA-CivicProduction052`.
  Use a copy of one. Do not write either donor. Disk evidence exists for both; live
  restoration has not yet been run with this probe.

## Run by the operator who owns the exclusive QA slot

1. Build with PowerShell 7
   `Build-Package.ps1 -ClientDirectory <Meitou versions/0.52.0>
   -Dotnet <.NET 11 SDK executable> -NewPackageRoot
   <new %LOCALAPPDATA%\Kenshi-Furniture052-Package-*>`.
2. Stage the generated `LEBFurnitureCustody052QA` as the **only** enabled
   mod in an isolated vanilla game shell and dedicated 0.52 client. Create a
   fresh ordinary `%LOCALAPPDATA%\Kenshi-Furniture052-Run-<id>\profile`.
   Copy the entire native donor slot to
   `<profile>\save\Bridge-QA-Furniture052` (copy only; never move it).
   Keep the copied save unchanged and keep the observer in Sho-Battai.
3. Set `KENSHI_PATH=<isolated shell>`, `MEITOU_DATA_DIR=<profile>`, and
   `LEB052_FURNITURE_QA=read`. Cold launch `--no-gpu --action-log off
   --mods-cfg "<staged mods.cfg>" --load "<profile>\save\Bridge-QA-Furniture052"
   --control-port <dedicated port> --quit-after 130`. Verify one loaded code
   mod. Advance only time to let the normal fixture registry populate while the
   observer stays put. Do not inspect/move items, take over any building, or save.
4. Pass requires two `FURNITURE052_EXACT` rows, each with a unique live fixture
   `/3` whose native `ContainerSave.KeyOf` resolves the exact disk field,
   the original town owner, distinct grids and different cargo, zero merchant
   references (all native squads with shops checked), and identical structured
   inventory entries including variants, quantities and slots. Receipts compare
   all fields and do not assume grid enumeration order. `FURNITURE052_END
   pass=True` is the only success. A different record, variant, unavailable
   interior or shop alias is a failure, never replaced with a substitute.
5. Exit without saving; optionally verify the exact copied save's hash and
   bytes were unchanged. A passing result means these two **existing** native
   residential fixtures restore. It does not qualify a city warehouse,
   employer permission, empty approved storage, transfer, routing or retail.

### Automated exclusive-slot runner

From PowerShell 7, run `Run-Isolated.ps1 -ClientDirectory <versions/0.52.0>
-Dotnet <.NET 11 SDK executable> -Donor Freight -Port 38446
-LaunchApproved`. `-Donor Civic` repeats the same assertion against the other
documented donor. There is no arbitrary path option. The runner rejects donor
reparse points, copies and verifies the entire slot into a virgin profile,
and checks the complete donor and copied slot inventories after shutdown
(including both `quick.save` hashes). Only the comparison QA mod is enabled.
The runner issues only pause, bounded time steps, and quit; it does not move
the observer or access items, trade, or save. It requires a clean exit and
both exact same-owner witness lines plus the terminal PASS before writing
`PASS.json` outside the slot. Logs remain in the isolated run directory.

### Coordinate frames in the native 0.52.0 save

`ZoneSave.WriteVisited` uses `SaveZoneBuilder.FromLevel`/`Complete`.
`SaveZoneBuilder.LevelEntries.Entry` copies the authored
`GameInstance.Position` unchanged into the disk `FcsInstance`.
Separately, `WorldLevelData.PlaceOnGround` and `PlacementHeights.StandOnGround`
resolve gameplay height against terrain plus the authored height policy;
`BuildingPlacements.Resolve` uses the resolved `WorldY` (or its terrain plus
placement-Y fallback). These Y fields are therefore not interchangeable.
The exact ID, record, owner, zone and X/Z bind the disk parent; then this QA
requires the unique native child record and validates the live fixture against
that child in full resolved world XYZ (maximum 1 unit). The disk/authored
parent Y values remain visible in the diagnostic, not compared as elevations.
