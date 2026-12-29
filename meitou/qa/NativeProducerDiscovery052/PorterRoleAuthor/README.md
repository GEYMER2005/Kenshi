# Independent native data-only city porter role

Private authored-only alternative to the dry workshop fixture; same independently
validated empty base-world terrain but entirely fresh namespace and unique native
spectator start. These two scenarios must NEVER be mounted together (overlapping
geometry). No existing fixtures, ordinary mods, saves or game data changed.
No runtime claimant, launcher, override, order or inventory writer.

Author with the installed .52 SDK only:
dotnet run --project PorterRoleAuthor.csproj -p:SdkDir=D:/Kenshi-LEB-Test/client/0.52.0 -- D:/Kenshi-LEB-Test/CityPorter052-DataOnly-YYYYMMDD-HHMMSSfff

Requires fresh physical D-only output and exact native base fingerprint. Uses
actual vanilla source templates. FCS reader/writer round-trip and native
GameDatabase, WorldLevelData, TownBuildings, ResidentHomes, AiDatabase and
StartPlace verify unchanged existing world placements, exact unique private
owner/town/home/production endpoints, one class4 free resident, no slaves,
prisoners, other squad members or housemates; ordinary unforced new game start
resolves exact native town on seeds 0,1,7,23. No stock or job is seeded. A
scratch native machine constructor at tick 0 (no world simulation steps) confirms
native output 0, all receiver inputs Count/Level/StrayCount zero, no operators.

Important decoder detail: the native role package's missing explicit Squad and
Squad2 goals may inherit the Leader list. Appending a leader goal naively leaks
it into these roles (actual first regression failed). The new package instead
materializes the original fallback lists exactly before adding only 37211 to
Leader at the native work row's all-day weight/window. Raw FCS links (normalized
only by removing the new goal and semantically equivalent fallback lists) and
actual decoded original per-role entries are compared. Sleep, emergency,
pretend labour, squad protection, real labour 189, home and patrol remain
unchanged. No added porter goal to Squad, Squad2, Slave or Unused. Native
task enum 37211 checked absent from base records, distinct from dry 37201–03.

The new leader admission permit is evidence only. Actual virgin scratch data
is fed into the generic Discovery and empty CityPorterLedger, which must refuse
a stock discovery (no source stock) and report no offer. No fabricated actor
generation or receipt. The future serial native chooser adapter must re-read
real scope, independently prove extant stock, free and lawful resident, and
validate the ledger's offer/acceptance/end before any job; not provided here.
This is the data-level vacancy template, not actual acceptance or transport.

Verified package: D:\Kenshi-LEB-Test\CityPorter052-DataOnly-20261230-010844617.
Four exact files and role/window/permit/scratch evidence in OFFLINE-FIXTURE.json.
Build 0 warnings/errors, actual offline native FCS decoder and zero-stock
ledger guard passed. No live launch.
