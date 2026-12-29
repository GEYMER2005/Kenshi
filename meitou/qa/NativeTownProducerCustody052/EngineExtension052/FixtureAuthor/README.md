# Read-only dry workshop fixture author

This data-only QA overlay deliberately does not include an engine patch, startup, code mod, save, assigned worker, or items. Re-run in the physically separate D lab:

    dotnet run --project FixtureAuthor -c Release -p:SdkDir=D:\Kenshi-LEB-Test\client\0.52.0 -- D:\Kenshi-LEB-Test\DryWorkshop052-Package-yyyyMMdd-HHmmssfff

The exact native FCS overlay is private town 18205330-LEBDryWorkshop052QA-INGAME, town record 18205331, owner faction 18205332, quarry 44.11:18205333 with native 2073 model and source recipe 1517, unpowered manual processor 44.11:18205334 with native 1863 model and transform recipe 1516, one home 44.11:18205338, one free Civilian 18205335 as sole leader of private squad 18205336. Suffixes are in the emitted OFFLINE-FIXTURE.json. The two workplace centers are 140 units apart; native resolved positions are (56295,978.6853,-94085) and (56295,969.10236,-93945). The planned role decodes with vanilla goals 189 and 43 only: no pretend work, guards, household vendor lists, slave roles, captives, or forced appointments. The house exists only because normal native ResidentHomes would not create an authored resident without an eligible home. The private faction and town inherit no population references. There is no author-written raw stone, flour, starting inventory, stock timer, or outpost magic.

Validated using the official SDK FcsWriter/FcsReader, level writer, actual merged GameDatabase/WorldLevelData, native TownBuildings/ResidentHomes and AiDatabase, plus freshly constructed native TownWork instances in a zero-tick in-memory shell. That last check proves source/output and target/input/output begin zero; no ordinary game was loaded or ticked. It does not show walking, native actual staffing, route geometry, dry quarry yield, first transfer, work completion, or persistence. Only packages with a complete OFFLINE-FIXTURE.json from a successful author run are candidates for the later separately approved isolated observer.

## One claimed-goal sibling (data only)

Append `--claimed-sibling` and use a virgin D path
`DryWorkshop052-ClaimedSibling-yyyyMMdd-HHmmssfff`. This labels an independent
alternative to the exact pinned original overlay: do not mount both. The
private task record 18205339 has the vanilla real-work task schema and
`enum=37201`; only the existing private squad's leader AI package 18205337
gets the extra link. Exact native work tuple `(0,24,100)` is preserved on
the existing link and used for the added link. Native decode observes
goals 43, 189, 37201, all-day with positive weight. No idle selection or goal
lifecycle acceptance is implied. The stripped sibling must reproduce the
pinned original FCS bytes, and both level files must be byte-identical.
Disabled and active engine tests must use the **same sibling bytes**; the
result here never mounts an engine extension, code mod, save or native start.
The author also loads the exact pinned spectator FCS file into the same
native GameDatabase (read-only; it does not copy or change the start file).
The existing start and new goal share numeric 18205339 but retain separate
fully qualified IDs and distinct decoded references.
