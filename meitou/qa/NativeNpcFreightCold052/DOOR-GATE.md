# Door gate: what the installed Meitou 0.52 engine actually exposes

The unchanged cache replay bound both native meshes at tick 750, then hit the
previous aggregate door gate; this cannot alone assert door was present/closed.
The earlier V3 annex-only native fixture log explicitly observed exact door #0
Closed and unlocked. The original clean annex saved parent has state0=0,
locked0/wants lock0/broken0=false, same established Empire owner. Inspect current
fixture identity, kind, owner, mesh/spot, lock/broken, observed motion, and actual
Sight place at exact contact separately. The source-only diagnostic does this
without weakening the closed/locked guards or changing any packaged runtime.

The installed managed assembly's public LockSystem.CanEnter(World, int slot,
Vector3 target) is a read-only broad classifier, not an ordinary-open permit.
It can return true early for nonmapped place, same room, unshut room or rental.
Otherwise its final native comparison is WayThrough(...) > None, with
None=0, Unlock=1, Bash=2, Pick=3, Cut=4. Private WayIn's IsMine branch can
return Unlock before competing actions, but CanEnter alone loses the distinction.
Do not invoke private planning APIs, execute commands or interpret true as access.
Dedicated PathService takes actor/radius/water/road, not a permission-to-open flag.

Installed FixtureRegistry.WriteBuilding serializes DoorMotion to Ints[stateN]
and OpenAmount to Floats[doaN], indexed by DoorIndex. Restore reads them,
clamps stateN to 0..3, and applies Motion/OpenAmount respectively. Actual
DoorMotion values are Closed=0/Open=1/Opening=2/Closing=3. This verifies saved
encoding and gives a candidate explicit positive-control value, not proof of
an opening action nor of equivalent authored-level behavior: the level-only
KeepsLevelDoorState check marks restored only a Door-kind IsGate fixture with
stateN present. The regular V3 house door is not a suitable proven authored
open-state control merely by editing that field. Do not edit the existing
annex or its saved slot, relax checks, reuse a cache for changed data, or
launch another identical closed-door trace. A distinct actual authored gate
is a different test, and must prove its live open state/config independently.
