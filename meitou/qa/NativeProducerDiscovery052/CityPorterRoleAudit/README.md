# Eyesocket role audit and city porter admission (read-only)

Run dotnet run --project RoleAudit.csproj -p:SdkDir=D:/Kenshi-LEB-Test/client/0.52.0.
The executable reads only the audited D vanilla GameDatabase through the .52
LoadOrder, ResidentHomes.Entries and AiDatabase.Packages. ROLES.txt is its
actual decoded output. It does not construct a World, alter an AI package or
generate a resident. Native decoder Problems=0.

The fresh isolated Eyesocket native witness measured 37 broadly qualifying
free owner-faction actors, two water at t18000, exact empty farm input and
zero operators. There was no unique exact free Civilian candidate, and no
path was submitted. That result is consistent with the placed native roles:

- All seven actual authored resident templates: no linked class4 Civilian
  among leader/squad/squad2/choosefrom records; classes 2 guard, 3 merchant,
  5 noble, 7 slaver. Their normal free role packages have no native goal189.
- The Clothing shop only has 190 pretend labor in Slave role. Other slave
  roles contain cage/follow orders. None is a lawful candidate.
- Four bar templates (Headshot, recruit list, Ray empire pro-slave, Garret)
  are not authored home-resident templates. Garret's squad and squad2 can
  include class4 Citizen 465-gamedata.base, but his template also links a
  slave squad. Their normal free role goals are protection, patrol, relax,
  medic and shopping; no explicit porter/farm/189. The prior broad census
  cannot establish a particular bar member is live or eligible. Never
  assume it authorizes portering.

## Data-driven future city porter role

Distinguish a city job vacancy from a particular farm's preexisting operator.
A read-only serial planner would enumerate exact authorized town owner,
native source output counters/recipient live input slots and bounded deficit,
then advertise at most one unique vacant porter job per equal scope while
stock, lawful role and route qualification remain true. Selection is based
on the registered current role/package and genuine available free adult
resident, not NPC record/name, nearest distance alone or preexisting WorkPost.
The first safe prototype can use an explicit separately authored opt-in
free civilian/porter package: decode and verify a single added normal
chooser goal and original safety/sleep/emergency duties. The normal native
chooser, not a QA job setter, must choose it.

At native serial preflight require real owned town and nonshop authorized
home, exact Role (not Slave), same owner, actual class Civilian, not captive
or already bound to another duty/contract/player order, no coercion or
automatic reassignment of guards, traders, unique recruits or other factions.
An existing resident without an eligible role is a negative, not permission
to rewrite its live package. A future general recruitment/role-offer layer
needs explicit scoped owner authorization and its own native acceptance proof;
the base engine does not model human-style employment consent merely from
being in the same faction. Do not equate role admission with right to stock.

Source: src/Meitou.Simulation/Ai/ModGoal.cs delegates finite parallel read-only
Desire through ModGoalAsk; Start/End are serial and caught, with
BeginCharacterSetup. ModGoalAsk.cs exposes current role, faction, squad,
town, package, running state and game-time values, but not every custody
fact. Publish an immutable, fresh generation-specific candidate offer only
after serial owner/eligibility/site/route verification; Desire reads that
offer, returns zero for ineligible/stale, does not scan or mutate world.
Use existing normal authored goal link and native chooser (the dry fixture's
37201 demonstrates the narrower mechanism); require native Held/Start
before claiming exclusive vacancy. Serial Start must recheck exact identity,
authority, nonconflicting duties, slot/recipe/stock/route and reject wrong
world/tick, no forced task, direct AssignWork, inventory write or retry.
Role loss cancels before pickup; after pickup ambiguous custody freezes.
Wage/commerce authorization and physical transfers remain separate tests.

## Recommended non-slaver second regression

Vanilla Holy Farm exact town 7-Newwworld-INGAME/18024-Newwworld.mod,
Holy Nation owner 1083-gamedata.base. The native decoder now independently
confirms resident templates farm village barracks 43928 and farmland
residential 43930 both reference Holy Farmer 43929 class4 with no slave
or prisoner links, plus goal189 enabled 0–24 for Leader/Squad/Squad2.
Sleep/pretend-work/guard-protection remain normal competing duties. This
is a valid distinct data-level ordinary-worker scene, not proof a free
worker was alive or available to carry at a particular tick. The exact
already audited Well 24.25:2948-Newwworld-INGAME and Wheat Farm
24.25:2745-Newwworld-INGAME provide a native water-related second regression
only when actual dry demand, stock, owner, legal role, loaded mesh and
appropriate native available worker are independently observed. Previously
tested Holy Farm variants have mixed water/nav outcomes; do not treat
static data or the earlier Eyesocket run as cross-site transport proof.
A small explicit authored same-city porter vacancy sibling, or an approved
native hire mechanic, may be assessed independently once a worker pool
exists. No runtime was launched or edited as part of this audit.
