# Native warehouse order: isolated 0.52 cancellation

QA only. Calls existing FencedBusinessTransactions, PreparedNativeQuoteBinding,
PreparedNativeCarriedReservation, and PreparedNativeCargoReturn. Consent is a
scripted acknowledgement on a verified native quotation, not a GUI click.
The driver does not create goods or change cash, inventories, tags, or routes
directly. The checked scope is unpaid pickup, cold return and replay; not paid
delivery or movement.

## Fixture prerequisites

* Isolated writable copy at
  %LOCALAPPDATA%\Kenshi-OrderCold052-Run-<unique>\profile\save\Bridge-QA-OrderCold052\quick.save.
  MEITOU_DATA_DIR must be that isolated profile. Do not reuse the normal game,
  ordinary save, shared symlink, prior journal marker or prior order payload.
  Only one player/seat, default native vendor cats.
* Same live seller, player and non-player porter have durable Meitou LastingIds.
  Seller owns the exact native counter and is not the porter. The depot is a
  separate same-owner active native storage machine. The business must expose
  a verifiable physical shelf catalog and the exact plain SKU is present at the
  depot but absent at the native counter. Use extant goods or record any fixture
  staging separately before measures. The porter must already be awake, have
  capacity and be within native contact of the depot (including interior and
  elevation). The probe does not set IDs or move anyone.
* Create profile\order-cold-052.json with case-sensitive keys Counter, Depot,
  Owner, Record (exact native record strings), Buyer, Seller, Porter (unsigned
  64-bit JSON numbers, not quoted or rounded), Units (positive integer).
  Keep this config identical throughout. If these witnesses are not known,
  acquire them in a separate setup pass. A missing actor, invalid quotation
  or out-of-contact porter will not advance the mode.

## Launch and verification

1. Build with .NET 11: dotnet build NativeOrderCold052.csproj -c Release
   -p:MeitouClientDirectory=<0.52.0>. Copy the DLL and meitou.json to a new
   LebOrderColdQa052 folder in the isolated game copy. Stage a normal empty
   Meitou .mod marker named LebOrderColdQa052.mod; enable only that mod by a
   separate --mods-cfg (not the regular launcher).
2. New process with LEB052_ORDER_STAGE=pickup, --load <exact isolated slot>.
   Open actual native trade window for the configured seller (control command
   may be used). Advance until PASS pickup, then quicksave the same named slot
   and exit cleanly. Do not save an unarmed run. Revision 2 means native tagged
   cargo with both purses unchanged.
3. New process in return mode, same exact slot/config. Wait for PASS return:
   physical stock restored to original depot and both purses unchanged.
   Quicksave the same named slot and exit cleanly. Cold roster drift or lack of
   contact is a fixture failure, not a successful return.
4. New process in replay mode verifies the durable terminal row and rejects a
   repeated return/payment without state changes. Require clean native startup
   and exact loaded mod list in each phase. Compare the three logs via
   ./Compare-ColdOrder.ps1 -PickupLog pickup.out -ReturnLog return.out
   -ReplayLog replay.out -Units <N>. Don't put local logs/saves/builds in Git.

The QA DLL compiled on installed Meitou 0.52.0; none of these runtime phases,
GUI clicks, or autonomous movement were accepted when writing the harness.
