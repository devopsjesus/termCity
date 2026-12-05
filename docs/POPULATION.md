# Population and city engine

TermCity plays by one of two rule sets (`GameConfig.Rules`):

- **Classic** is an explicit sandbox ruleset: a steady stream of families, a flat tax, no utilities and no disasters.
  It is also used by focused simulation tests, but never selected as a fallback for incomplete saves.
- **Full** is the default for new games. Everything below describes Full.

Everything is deterministic for a seed. Nothing in `TermCity.Core` knows about the UI.

## Enclosed settlement growth

### Residential construction

Fresh normal games now use a hall-only workforce. Founding grants six workers
and arrivals stop at the current hall's capacity. There is no residential
zoning or household growth. The household rules below describe legacy and
diagnostic games, not the new opening.

The starting stockpile pays for the **Motte and Bailey**, a **Town Well**,
a **Woodlot**, and a **Quarry**. Once the supporting building is complete,
right-click forest trees or rocky hillsides to start harvesting. Workers harvest reachable
designations automatically. Woodlots store wood and still supply fuel;
Quarries extract stone from hills within 24 cells. Roads are optional,
but water crossings need a bridge.

Click the stockpile in the top bar to see storage, staffing, production, and
the next hall upgrade. Wood and stone pay for construction, repairs, and hall
upgrades instead of gold. Hall upgrades increase worker capacity and replace
population-based unlocks. There are no taxes, loans, or routine upkeep.

Fresh normal settlements use the approved full-size pack-native Stone Home
and persistent founder by default. The home plot is 10x10 rather than 5x5.
Founding proves a joint fit for the hall and at least two complete
future Stone Home plots, with shared gate, door, hall-step and repair clearance.
There is no fixed 64x64 minimum or separate 68-cell map-side restriction;
64x64 remains comfortable guidance. The proof does not construct, reserve,
zone or populate the two home plots. New normal settlements do not receive a
free well or woodlot; the player purchases those separately. Legacy saved
configurations retain their supplied-starter behavior.
Automatic normal growth uses only approved pack homes. Procedural housing
grades are excluded from infill, zoned growth and density redevelopment;
existing saved homes are preserved. Stone Home capacity stays eight, with ordinary family arrivals,
demographics, taxes, utility use and services. Larger plots do not create extra
residents. Construction remains simulation-driven, with seven shared visible
pack-native phases; paths and services use the actual door position. Connected
wall extensions admit these homes through the same enclosure/access checks.
Only the Stone Home tier is integrated so far. `--legacy-housing` and
`--no-hero` opt out independently for a fresh normal game; the old opt-in flags
remain aliases. New City applies the current defaults, while restarts, loaded
configurations, geographic scenarios and diagnostic fixtures retain their
established rules. Serialized configuration field defaults remain backward
compatible; interactive defaults are applied at the new-game boundary.

`CityGame.HousingPressure()` distinguishes actual residents, completed-home
capacity and usable spare rooms from pending construction, blocked sites and
remaining Slow-time construction duration. Pending buildings do not manufacture
residents or completed vacancies. These read-only diagnostics do not change
arrival quotas, capacities or immigration policy.

Both settlement infill and ordinary zoned growth reserve a whole home plot before
building it. A standard residence takes 30 seconds at Slow; additional levels,
larger plots and courtyard wings take longer. Construction follows simulation
time, pause and speed, even when the site is offscreen and before sieges unlock.
Each daily growth allocation commissions its own site once; pending sites are
not completed vacancies and worker snapshot retries cannot commission them twice.

The visible sequence is foundation, structural frame, walls, roof framing, then
roof covering and finishing. Nearby decorative civilians carry timber and work
with hand tools. These crews are not extra residents or jobs and require no new
labor assignment, material deliveries or gold payments. Their visibility budget
does not limit how many sites can make progress.

No residents, residential income, completed-home capacity or utility demand are
created by an unfinished home. On completion, a household arrives if its land
route and (for settlements) enclosure remain eligible; otherwise the completed
vacancy waits for normal immigration. Arrival tallies and weekly reports count
actual move-in, not foundation placement. Existing homes and founding starter
buildings are complete; loading an older save does not replay their construction.
Upgrades and redevelopment retain their existing occupant-preserving behavior.

Inspection and Building Status show the current stage and progress. Physical
stage changes wait if the founder occupies the plot, rather than building walls
through the hero; move clear to resume. Demolition cancels the site immediately.
Dezoned sites are cancelled on the next simulation update. Active sites and their
progress are included in saves and independent worker snapshots.

Founding a motte-and-bailey enclosure reserves its walls and raises the hall.
New normal cities purchase fuel and water services separately; legacy
supplied-starter configurations retain their well and woodlot.
Immigration and business demand commission individual buildings on shared,
unzoned interior land, rather than reserving residential/commercial/industrial strips.
Site scores combine service-backed land value, proximity to the seat, gate traffic,
nearby homes, trade variety and space between buildings. Markets and supply shops
prefer customers and the gate; blacksmiths, woodsmiths and armories favor peripheral
working sites. Paths, gate approaches and access to existing buildings remain clear.
No road, outside road connection or manual zoning is required.

Wall extensions use actual closed regions rather than an enlarged bounding rectangle.
New arrivals and organic infill require a closed region whose wall network connects
to the original bailey and whose interior is reachable through gates. Standalone
closed outposts remain empty until their walls connect; roads alone do not qualify.
Internal walls can make a courtyard inaccessible until a gate is added. A breach
or blocked entrance stops arrivals only in affected areas. Established households,
births, buildings and worn paths are retained; ordinary raid casualties and the
normal demographic simulation are not suppressed.
Both vacancy refilling and new plot development enforce this rule. Expanded homes
receive their complete internal zone classification and still count as one building.
Dry-land walking remains valid without roads, but routes cannot cut through walls.
Founding and drawn walls may cross water using a shallow arched base and iron
grates extending below the surface. Logical water and river flow remain unchanged:
grated passages are not bridges. Starter buildings and homes still require dry
plots reachable from a dry gate; land across an unbridged river is not automatically
eligible just because a continuous wall encloses it.
Residents can connect separated enclosed banks through the daily path-building
system. At most one short pedestrian bridge is built at a time, free of gold
cost, across no more than eight water cells. Four daily work increments complete
the timber deck and activate walking, deliveries and further bank development.
No resident or service can use an incomplete crossing. Construction pauses while
its enclosure or banks are blocked; wall grates and unbridged wide water remain
barriers. Neither bridge construction nor completion changes logical water, river
flow, road types, housing capacity or normal demand.
Territory eligibility and construction safety share the same dry-land flood and
physical gate crossings. Gate cells are transit, not residential land; a boundary
cell must not falsely strand buildings in another connected region. Proposed
construction is still rejected if it removes access to an existing building.
Empty-land inspection distinguishes enclosure, gate/land-route, complete-plot and
construction-access failures from demand or ordinary site preference. Reported
eligible sites pass the same safety check used by development; diagnostics do not
create residents, alter demand, require roads or advance the simulation.

Higher-value homes take broad, low courtyard plots where complete wings fit. Once
60% of the developable core is occupied, new low-value infill can use four-story
timber shanties, and three-story wall houses attach to the inner wall face. Existing
homes are not automatically replaced by shanty towers. Wall cells,
towers and defenses remain intact, with an inner repair alley and clear gate approach.
Redevelopment preserves existing households: additional residents still arrive through
normal immigration. Services, jobs, taxes and upkeep count each multi-cell building once.
Only occupied footprints carry the internal residential/trade/workplace classification;
vacant land is never zoned. Wall-network saves retain established territory, geometry,
shared health and gate state. Older rectangular-settlement saves are unsupported
and rejected explicitly, without rewriting the file. Populated legacy scenarios
without a founded bailey keep their existing behavior.

Bailey journeys form natural paths between reachable buildings, including neighboring
homes, rather than seeking roads. Growth and use compact these interior trails over
time; wall cells and exterior land are excluded. Existing interior wear survives saves.
Fuel pollution is local: Charcoal Burners keep their output and smoke strength but
reach only six cells (with a fading fringe to 7.5); Woodlots remain clean.

Fresh normal random maps place caves at seeded landscape sites, independently
of founding. Placement keeps new settlements away from cave mouths and
reserves their physical approaches. Initial density guides are one small-map
cave, two or three medium-map caves and four or more large-map caves, subject
to actual terrain and simulation results rather than fixed mandatory counts.
Temporary enclosure constructors never create caves. Legacy loads, restarts,
geographic scenarios and existing diagnostic defaults retain their behavior.

One goblin scouting mission per cave explores at 1.5x normal goblin speed.
Large-structure perception reaches 40 cells, subject to physical line of sight;
ordinary combat ranges remain unchanged.
Discovery requires physical perception of the settlement and a return trip
to that cave. Killing a reporting scout prevents the report; a later expedition
can try again. Reported knowledge is permanent and saved. Raids require both
a successful report/preparation and permanent 100 population. Orcs and armored
goblins may join the first reported raid in this mode; the legacy Orc milestone
remains 250. Cave count does not multiply the global assault allocation.

Normal cave assaults reserve an exact finite roster under the unchanged budget
`min(120, 20 + 4 * assaultNumber + 8 * (tier - 1))`. Active and queued attackers
together cannot exceed 120. Deterministic groups emerge over roughly 16-20
simulation seconds; a blocked mouth defers at the same origin with an explicit
warning, never an alternate spawn or teleport. Queued attackers keep an assault
unfinished even when the visible enemy list is empty. Countdown, repair staging,
first-species warnings and save validation account for that distinction.
Snapshots, undo, saves, pause and speed retain the release plan and progress.
Explicit requested-count debug waves remain immediate and exact.

At the permanent 100-person milestone and, for scouting cities, a returned cave
report, the siege loop starts. Raiders approach over dry
land, attack individual components, and can breach walls. Towers shoot automatically;
wall-top defenses add short-range splash or longer-range siege fire. Population
milestones permanently unlock weapons and wall materials and also strengthen later
goblin waves. Combat state is part of saves and paused undo, not an ambient visual effect.
Civilian repairs continue during combat and scale with residents, occupied industry
and active services. A 100-resident debug starter with two industries and three services
provides 63 HP per siege second, up from 5.25. Instant gold repairs remain available.

Physical anatomy no longer grows with population tier: goblins remain approximately
4.5 feet tall and Orcs average 6 feet. At permanent 1,000 souls, a one-time scout report
schedules the first tree/stone/mud troll wave. At least twenty siege seconds of warning
remain for a next-wave introduction; a later unlock defers introduction by a wave.
Trolls have deterministic, persisted individual heights between 8 and 11 feet and
species-specific health, damage, speed and attack intervals. No aging, regeneration
or climbing system is introduced. Mixed waves retain the shared 120-attacker cap.
All species use the ordinary siege breach consequences.

Building plots reserve five world cells per authored model cell, while population,
jobs, upkeep and service outputs remain per complete building. Larger reserved land
does not manufacture residents. Dense housing preserves households during redevelopment;
inner-wall housing now leaves the reserved structural/repair corridor clear.
At 100 souls, Archer Barracks and Guard Posts recruit finite rosters of archers and
soldiers, funded by upkeep. Archers climb gate/tower ladders to wall or tower decks;
automatic soldiers stay inside, covering gates and corners until enemies breach.
Direct player move/attack orders can still send troops to reachable destinations;
manual move/attack orders return to automatic defense when completed. Legacy
waves introduce Orcs from 250 souls; scouting-mode raids may introduce them
from the first reported 100-person raid.
Permanent unlocks remain after population declines; this does not add road requirements.

## The loop

Each game week, in order:

1. **Arrivals** (`CityGame.PlanWeek`/`MoveIn`): families arrive at a rate of
   `MaxNewResidentialPerWeek + max(filled homes, population / 5) x MigrationRatePerWeek`, scaled by the city's
   *attraction* and stochastically rounded. A hamlet always gets its few families; a city's inflow compounds with size.
2. **Businesses** open in proportion to residents and the *business climate*.
3. **Population engine** (`PopulationEngine.RunWeek`): the harvest and grain store, births, ageing, deaths, emigration,
   abandonment, business closures, density changes, feast days, then disasters (fires, raiders, plague, floods, quakes).
4. **Settlement** (`Settlement.RunWeek`): the town's rank and, at Michaelmas, the crown's tribute.
5. **Treasury**: tithes and rents in, upkeep out, interest on any loan, and an insolvency event if money runs out.

## What people feel

### Demand and vacant land

Demand bars describe **growth pressure**, not a shortage of zoned land. Empty zoning
does not satisfy resident or business needs and does not change the bars by itself.
Residential pressure comes from the same expected weekly migrant-family rate used
by `CityGame.PlanWeek`, including attraction and seasonal travel under Full rules.
Positive pressure can therefore remain visible while families move into zoned homes;
existing homes with spare room are filled before new houses are built.
Within each group, residents prefer the shortest reachable road approach, measured from
the property perimeter to the visible road bed. Equally close choices remain varied;
farther plots and roadless settlements remain valid when nearer space is unavailable.
This preference does not change arrival quotas or require an outside-connected road.

Commercial and industrial pressure uses the lesser of expected weekly business
arrivals and remaining supported building slots, divided by total supported slots.
The arrival rate includes the same business-climate multiplier used by weekly growth.
Missing customers, full supported capacity or zero trade climate show zero demand,
even when many plots have been zoned. Fractional arrival rates mean some weeks may
have no growth; the bars are forecasts, not promises that every plot fills immediately.
Weekly arrival quotas are sampled at the start of each week. Forecasts reflect current
conditions; arrivals already scheduled for this week may finish after conditions change.

Full-rules business demand and growth capacity share the same housing measure:
the larger of households (including pending residential removals) and population
divided by five. Classic uses occupied residential buildings. Existing business
buildings pending removal still count until they are actually removed.
`Demand.ExpectedArrivals` and `Demand.SupportedBuildings` are shared by growth
planning and demand computation; reading a forecast does not advance random state.
Demand tooltips and reports show forecast rates and separate local blockers:
missing complete plots, road overlaps, unreachable land and low attraction/trade climate.
Demand may be positive while a particular plot is unsuitable; that is not missing demand.

`CityAnalysis.Assess` builds a `CityIndicators` snapshot whenever the layout, budget or week changes. Each home has a
happiness of 70 minus charges, each in points:

| Charge | Cost |
|---|---|
| No power / no water | 30 / 25 |
| Smog | 0.32 x smog x scenario sensitivity |
| Crime | 0.28 x felt crime (the sheriff, greens, taverns, the faith and schools cut it) |
| Fire, health, schools, greens | up to 12 / 14 / 9 / 8, scaled by how much of the city's need is unmet |
| Unguarded (no castle or watch reaching a big enough town) | 7 |
| No solace (no chapel or church in a town big enough to want one) | 4 |
| Hunger | scaled by how far the grain store has run dry |
| Traffic | up to 18 |
| Unemployment | 45 x (rate - 6%) |
| Taxes | rate above the scenario's fair rate, clamped to -4..20 |

Walking distance and distance from roads do not reduce happiness or generate
resident petitions. Roads remain optional travel-speed boosts; actual service
delivery delays and capacity shortages still affect the services residents receive.

Service *need* grows with population (fire from 300 people, the sheriff 600, physic 700, schools 450, greens 900, defence 400, faith 500), so a
hamlet is not punished for lacking a sheriff it does not need yet. Jobs come from working commercial and industrial buildings plus a base of
informal work, so a few families are not "unemployed" before the first shop opens.

Locked services are not expected: their missing coverage does not reduce happiness or
trigger petitions until at least one building of that service kind is permanently unlocked.
Fire, sheriff, physic and learning begin at Growing Hamlet (250 souls); commons begin at 500.
Faith, defence and starter supplies have ungated options. Expectations remain available
after a population decline, matching permanent building unlocks. Status reports label
locked services "not expected"; newly available services distinguish missing dispatch,
slow arrivals and capacity.

## Attraction and climate

- **Attraction** = comfort (happiness 32 to 70 mapped to 0..1) x job availability x scenario appeal. Below happiness 32
  nobody new arrives. It scales arrivals from 0 (none) to 2 (a boom).
- **Business climate** falls with excess taxes, unfilled jobs, crime, congestion and shortages of power or water. Below
  about 0.4 businesses close.

## Demographics

Medieval lives are short and hard (see [MEDIEVAL.md](MEDIEVAL.md)):

- Children grow up in about 18 years; adults retire after about 47 working years, though 20% of elders still work
  and 12% of children already herd, glean or are apprenticed.
- Yearly mortality: 5% children, 1.8% adults, 16% seniors, reduced by physic (the Health service).
- Births: 0.14% of adults each week, scaled by happiness.
- Emigration: when happiness is under 42 (or unemployment high) the unhappier of two random homes loses 1-3 people.
- Homes below happiness 40 can be abandoned; failing businesses close.
- Famine adds deaths and emigration; plague adds weeks of extra deaths blunted by physic.

## Seasons, grain and famine

Grain management starts at the permanent **Village (500 souls)** milestone.
Market Cross and Granary unlock at the same milestone; Guildhall keeps its later gate.
Before Village there are no grain imports, consumption, hunger penalties, famine events,
or grain petitions. The sidebar shows the unlock instead of a warning gauge.
After reaching Village, grain rules remain active even if the population later falls.

The year starts in midwinter: winter weeks 49-9, spring 10-22, summer 23-35, autumn 36-48. Farmland yields at harvest
(`Harvest`): the town keeps a grain store measured in weeks of need, households keep up to 10 weeks in their own bins and a
Granary raises the cap (up to 78 weeks). The harvest quality is rolled each autumn (volatility scaled by the scenario),
so a poor harvest drains the store. A town with an empty store buys grain from merchants for gold if it can; a Market
Cross or Guildhall widens the reach and cuts the price. With neither grain nor gold, **Hunger** rises, happiness drops,
people die and leave. Summer is the season of plague and fire (`Seasons.PlagueFactor`, `FireFactor`); winter slows travel.

## Disasters

- **Fire**: ignition 0.009% per building per week (more in summer, more in tall wooden buildings); it spreads by fuel and
  is stopped by a Fire Watch.
- **Plague**: 0.6% weekly chance in a town of 250 or more; it lasts weeks and kills 1.2% of the town a week without physic.
- **Raids**: 0.7% weekly chance in a town of 150 or more, higher with hunger and tribute arrears. A garrison (castle tier)
  or a sheriff turns them away; an unguarded town is sacked.
- **Floods** and **earthquakes** are unchanged and scale with the scenario's risk.

## Settlement: rank and tribute

`Settlement.RankOf` assigns a rank from size and standing: Hamlet, Village (120 people), Market Town (800 and a market),
Borough (5,000, a market and a keep) and City (25,000, a market, a castle and a church). Each rank above Hamlet lifts the
tithes on shops and workshops by 3%. At Michaelmas (week 39) the crown's reeve takes about 2g per soul, trimmed by the
strength of the lord's seat (12% per tier) and the rank (8% per rank). A town of under 150 people is below notice. A
shortfall becomes **arrears**, added to next year's bill, and makes raiders bolder.

## Density

Starter homes, market stalls and workshops normally occupy one logical cell.
Growth may choose a rare 1x2, 2x1 or 2x2 variant, but new default zoned buildings
never exceed 2x2. A single zoning click reserves one minimum 1x1 plot, so thin
strips and lone clear cells can settle. A larger visual plot is still one building:
capacity, households, jobs, taxes and upkeep are not multiplied by footprint area.
Compact footprints retain existing per-building population/economic capacities and tier gates.

Buildings come in three levels (house/apartments/tower, shop/office/skyscraper, factory/plant/complex). A building may
upgrade when population, land value (scaled by the scenario's density appetite), clear expansion space, fuel and water, and local
demand all allow it, and downgrades when land value collapses. City Grew! permanently opens population
eligibility at 500 souls for level 2 and 5,000 for level 3. Utilities, land value and the
lord's seat still apply. Current population or the highest achieved milestone satisfies the size gate.

## City-size progression and the optional guide

`CityProgression` is the shared source of milestones and building gates. A building's `MinPopulation`
rounds up to the next milestone (100, 250, 500, 1,000, 2,500, 5,000, 10,000); zero remains ungated.
The simulation records every crossed milestone, including on the final day before weekly mortality.
The session announces all newly crossed stages together in a pausing City Grew! dialog. The service
menu, placement preview, quote and final action all use the same permanent unlock check.
Existing saves retain their achieved population milestones and normalize current population on load;
already-built services continue working even if they now have a placement gate.

The F6 guide's Start-tab advice follows road access, supplies, first occupied homes, employment, finances, happiness
complaints, space for expansion and the next milestone. Dismissing it changes only coaching, and
F6 can enable it again. Unlock announcements and the F7 milestone list are always available.

## Money

Gold is the currency (`Fmt.Money` prints `15,000g`). Tithes and rents (the tax) = filled cell value x tax rate, reduced by unemployment and unfilled jobs and lifted by education.
Starter supplies are a Woodlot (8,000g; 300 fuel; 40g/week) and Town Well (4,000g; 260 water; 20g/week).
These starter fuel/water supplies remain ungated and leave room in the 50,000g initial treasury for roads, care and reserves.
An Aqueduct is a larger option at 14,000g and 60g/week; terrain can increase its construction cost.
Utilities operate without roads. Fuel and water deliveries must have time to arrive over land
or bridges, and demand must fit supply. Unsupplied homes pay no taxes.
Area services route to residents by least travel time, without a hard radius limit. Their radius
sets a walking-distance timely-response target (`radius * 6 / 24` game days). Open land costs 6 travel units per step,
compacted paths 2, roads 1/rank; terrain modifies walking cost. Longer trips reduce timely
coverage but never end it. First arrival is delayed by travel time after construction.
Area service staffing is `max(300, radius² * 6) * effective funding` residents per provider.
Residents use their nearest provider; overload increases response time and reduces quality.
Bottom-right petitions distinguish waiting for arrival, slow response and nearing/full capacity.
Starter prices, utility outputs, population gates and special benefits remain unchanged.

Area-service ranges are 50% larger than the previous defaults (rounded up). Examples:
Fire Watch 27, Apothecary/Chantry School 18, Sheriff's Hall 24, Village Green 12,
Parish Church/Market Cross 27, Monastery/Stone Keep 42 and Castle 57 cells.
The increased ranges also enlarge response targets and radius-based staffing; prices
and upkeep are unchanged. Pollution and air-cleanup radii are not enlarged.

| Rebalanced upgrade | Construction | Upkeep/week |
|---|---:|---:|
| Charcoal Burners | 34,000g | 100g |
| Aqueduct | 14,000g | 60g |
| Gaol | 26,000g | 180g |
| Tavern | 6,000g | 35g |
| Stone Keep | 38,000g | 200g |
| Castle | 85,000g | 280g |
| Parish Church | 26,000g | 130g |
| Cathedral | 110,000g | 280g |
| Guildhall | 28,000g | 160g |

Road tiers already have better construction and running cost per unit of traffic capacity.

Buildings occupy complete logical cells. New civic buildings and automatic zone growth reject
cells intersected by the visible road bed, including angled-road smoothing and junction blends.
Road proximity gives a land-value and travel bonus, including roads not connected to the map edge.
Walking is permitted anywhere on land; bridges allow water crossings.
Buildings wear a new path segment toward the nearest reachable road each day; repeated journeys
compact it into a faster path. Paths persist but are not paid roads.
Established home gardens are protected from footpath wear and rendering. A journey may
meet a garden at its boundary, but cannot cut through it or hide its lawn and planting.
Paths connect to ordinary road approaches, not bridge decks or sides. Bridges remain
usable for normal travel and service deliveries, including crossings over water.
Natural footpaths never grow or render on hill terrain, even on flat terrace tops or
hill remnants leveled by nearby road cuts. Roads and ordinary service travel can still
cross hills. Existing hill wear stays in saves but is not drawn.
Existing buildings are not removed by the road-clearance rule.
Roads generated with the map have no upkeep. The city pays upkeep only for roads the player builds.
Expenses are the upkeep of every civic building (scaled by the funding level), local road upkeep, loan interest and
administration: a share of tax income (up to 55%) that grows with population from 2,000 up to 50,000 people, so large
cities cannot coast on surpluses.

The weekly finance forecast excludes variable grain purchases, tribute and disaster losses. Keep a
cash reserve for those, as well as at least 8,000g to replace a lost starter fuel supply. Care should
be added near homes and prioritized by actual complaints; smoky workshops belong in a separate district.

Funding a service below 100% saves money but gives only `funding^0.6` of the benefit (half funding is about two
thirds as good); an insolvent city's services run at half strength. Power and water are always paid in full. Loans are
limited to 40 weeks of income and cost 0.2% a week.

## Events

Fires, plague, raids, famine, floods and earthquakes, harvests, feast days and rank changes are reported through
`CityGame.EventOccurred` and the `Events` list. Milestones, upgrades, closures and insolvency are events too.

## Scenarios

`CityProfile.For(scenario)` tilts the shared engine (appeal, water, power load, crime, fire, flood, quake, smog, car
dependence, density appetite, fair tax). The pre-built cities are seeded by `ScenarioSeeder` with power plants, water
works and a lattice of civic buildings sized to the city, thinner or thicker depending on how well provided for the real
city is. Full service plots are reserved before the remaining district plots receive buildings and households.
Over two game years from the default start:

| City | Trajectory |
|---|---|
| San Francisco | Booms: high appeal, well served, little room, so it grows taller |
| Chicago | Steady growth on a deep trading and craft base |
| San Diego | Slow growth; water-limited and fire-prone |
| Los Angeles | Flat; smoke and crowding hold it back |
| St. Louis | Shrinks: thin services, flood and crime, low appeal. Fix services to turn it around |

## Playing it

- **City menu > Budget, taxes and loans** sets funding per service, taxes and borrowing.
- **City menu > City health report** lists every indicator, complaint and the latest events.
- The sidebar shows mood, jobs, utilities, the season and grain store, standing, net income and the top complaint; the inspector shows power, water,
  happiness and land value per cell.
- Place fuel, water, Fire Watch buildings, sheriffs, apothecaries, schools, greens, castles, churches, markets and granaries from
  the area menu (**Service buildings**).
