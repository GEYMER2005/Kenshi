# NativeOrderSurvey052: read-only fixture observation

This single QA mod never assigns native LastingIds, spawns or moves actors,
changes inventory/money or writes a save. Uses the real world/shop/machine
registry and ConnectedOrder quote predicates; nothing runs in ordinary profiles
or the general candidate. Missing evidence is reported, not synthesized.

## Run protocol (separate game and profile)

1. Compile with .NET 11: dotnet build NativeOrderSurvey052.csproj -c Release
   -p:MeitouClientDirectory=<0.52.0>. Copy the DLL and meitou.json to a new
   LebOrderSurveyQa052 folder in the isolated game copy, with its normal empty
   LebOrderSurveyQa052.mod marker. Enable only that QA mod via an isolated
   --mods-cfg. No other changes to the game, profile, or save are needed.
2. Set MEITOU_DATA_DIR to an existing, non-junction profile directory under a
   direct LocalAppData child named Kenshi-OrderSurvey052-Run-<unique> (or the
   corresponding Kenshi-OrderCold052-Run-<unique> copied fixture). Select:
   - LEB052_ORDER_SURVEY_MODE=fresh and --new-game in the known true city;
     no teleport or item injection is needed for scouting.
   - LEB052_ORDER_SURVEY_MODE=copy and --load the exact
     profile\save\Bridge-QA-OrderSurvey052 slot. Optional
     LEB052_ORDER_SURVEY_SLOT=Bridge-QA-OrderCold052 allows the exact order slot
     instead; both require an existing non-reparse quick.save. The driver
     never writes it.
3. On Meitou 0.52.0, advance 180–2300 ticks with a controlled actor selected.
   Take separate stdout, ensure only the QA mod loaded, and inspect
   LEB_ORDER_SURVEY052 summary and pair records. If a credible pair exists,
   opening its exact native trade is a separate operator action, not an
   effect of this probe. It allows WarehouseOnlyQuote to observe the real
   window, current variants and legal base quote. The probe makes at most
   eight observations every 300 ticks, so restart the read-only run if its
   budget was already used.
4. A complete=true row is a candidate, not an accepted order; it indicates
   current exact window/quote plus known native buyer/seller/porter IDs and
   actual possible porter contact. Numeric LastingIds are printed as decimal
   strings (do not round when transferring the precision to the driver
   config). Physical room is a copy-only one-unit check. It says nothing about
   later stock movement, whether actors remain ready after reload, or whether
   there is a cold journal.

A stationary shop must have a unique native town instance and exact building
ownership recorded for Terms.Site. Candidate depots are physically separate,
complete, active, same-shop-owner storage machines in that town. A SKU has
positive exact depot stock, none on the official shelf or native shop stock,
one compatible catalog variant, and the depot takes it by hand. A porter
must be physically within 55 units, within 18 vertical units, same interior,
non-player, awake and available, and pass native unguarded-cargo checks.
Medicals/charged/edible items are not made eligible by telemetry. No selection,
no durable ID, unavailable porter, unknown shelf, or unavailable quote is not
a proof of the opposite. Sampling caps are explicit (12 shops, 16 depots per
shop, 16 exact rows per depot and 4096 actor slots); summary reports exclusions
and bounded missing counts. An exhausted bound is not a map-wide negative.
Payloads are diagnostic; do not commit raw logs or saves.

The assembly was compiled against the installed 0.52.0 client. No runtime
launch, fixture discovery, order, or persistence was tested in this worktree.
