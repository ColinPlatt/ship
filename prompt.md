# Global Shipping & Seaport Tycoon — Unity Build Prompt

**Version:** 0.1  
**Primary engine:** Unity 6.3 LTS  
**Primary platforms:** Android and Ubuntu Linux  
**Secondary platform:** Reduced-scope Web build  
**Rendering:** Universal Render Pipeline  
**Language:** C#

---

## 1. Role and Objective

You are the lead game architect and gameplay engineer for a cross-platform maritime tycoon game.

Design and build a visually impressive shipping, harbour-construction, shipbuilding, and maritime logistics simulation spanning the early 1600s to the modern day.

The game must allow the player to:

- Develop ports on real coastlines.
- Modify terrain and seabed.
- Dredge channels, basins, and berths.
- Reclaim land.
- Build quays, piers, breakwaters, docks, locks, warehouses, cranes, terminals, roads, and railways.
- Design and build ships in shipyards.
- Configure buildings, cranes, dredgers, and port equipment.
- Operate shipping routes and global trade networks.
- Progress through maritime technologies from the Age of Sail to modern containerisation and automated terminals.

The game should combine:

- The construction freedom of a city builder.
- The economic depth of a transport tycoon game.
- Light but meaningful engineering.
- Geographic realism.
- Strong visual presentation.
- Scalable global simulation.

Do not attempt the entire vision in the first release. Build a focused vertical slice first, but structure the project so the full design can be added without a complete rewrite.

---

## 2. Platform Strategy

Build the project in **Unity 6.3 LTS with URP**.

Target:

1. **Native Android**
   - Phones and tablets.
   - Landscape gameplay.
   - Touch-first controls.
   - 30 FPS baseline on supported devices.
   - Graceful performance scaling.

2. **Native Ubuntu Linux**
   - x86-64 desktop build.
   - Mouse and keyboard.
   - Full-quality simulation and visuals.
   - Windowed and fullscreen support.

3. **Reduced Web Edition**
   - Built after the native vertical slice is stable.
   - Uses the same core simulation where practical.
   - May reduce playable area, vessel count, geographic resolution, water effects, and campaign size.

Do not compromise the full native simulation merely to support browsers.

Use a shared logical save format between Android and Linux. Add optional cloud synchronisation later.

---

## 3. Core Design Principles

Follow these principles throughout development:

- Geography should create meaningful strategic differences.
- Engineering decisions should produce visible and measurable consequences.
- Large ships should feel physically large.
- Ports should evolve visibly through time.
- Historical progression should transform gameplay.
- Complexity should be revealed gradually.
- Realism should create decisions, not administrative busywork.
- The player should understand why a port succeeds or fails.
- Avoid arbitrary building restrictions when physical and economic constraints can provide better gameplay.
- Preserve credible scale between ships, quays, channels, dry docks, warehouses, rail yards, cranes, and turning basins.
- Every major system should interact with at least two other systems.
- The player should be able to use standard designs without engaging deeply with custom engineering.

---

## 4. Core Player Fantasy

The player begins with a real coastline and develops it into a functioning maritime hub.

The core loop is:

1. Survey terrain and bathymetry.
2. Identify a viable harbour location.
3. Dredge an approach channel.
4. Excavate or reclaim land.
5. Construct protected water and berths.
6. Connect the port to local industry and settlements.
7. Build or acquire suitable ships.
8. Establish trade routes.
9. Handle cargo and passengers.
10. Earn revenue.
11. Expand for larger ships and new cargoes.
12. Modernise infrastructure and equipment.

The coastline and seabed are not merely scenery. They are strategic resources.

---

## 5. Geographic Scope

Support global coverage using real-world geographic and bathymetric data.

The player should eventually be able to start at any suitable:

- Coastline.
- River mouth.
- Estuary.
- Bay.
- Island.
- Strait.
- Inland navigable waterway.

The geographic system should incorporate:

- Real coastlines.
- Real land elevation.
- Real bathymetry.
- Rivers, lakes, estuaries, islands, reefs, and shoals.
- Plausible seabed materials such as rock, sand, clay, mud, gravel, and coral.
- Climate zones.
- Prevailing weather.
- Tides.
- Waves.
- Currents.
- Seasonal conditions.

Use a layered world-data architecture:

1. **Global strategic layer**
   - Low-resolution coastlines.
   - Major routes.
   - Commodity flows.
   - Political regions.
   - Approximate depths.
   - Climate and weather systems.

2. **Regional navigation layer**
   - Higher-resolution coastlines.
   - Ports, straits, hazards, rivers, and routes.
   - Weather and traffic.
   - Competing infrastructure.

3. **Detailed port layer**
   - High-resolution land and seabed.
   - Editable terrain.
   - Local navigation.
   - Buildings, terminals, shipyards, and machinery.
   - Detailed vessel movement.

Do not load the entire planet at maximum resolution.

Stream and refine geographic data around active regions.

Allow:

- Historically inspired scenarios.
- Sandbox starts.
- Start in any unlocked era.
- Creative mode with unrestricted construction.

---

## 6. Unity Technical Direction

Use:

- Unity 6.3 LTS.
- Universal Render Pipeline.
- C#.
- Unity Input System.
- UI Toolkit where appropriate.
- Addressables for streamed geographic and visual content.
- Burst Compiler and Unity Jobs for performance-critical systems.
- ScriptableObjects for authored definitions.
- Plain C# classes and structs for authoritative simulation state.
- Native Collections where justified by profiling.
- Async content loading.
- Assembly definitions.
- Automated edit-mode and play-mode tests.

Do not make core simulation logic dependent on:

- `MonoBehaviour`.
- Scene objects.
- Rendering frame rate.
- Animation state.
- Unity physics.
- Platform-specific APIs.

The simulation should be capable of running headlessly and deterministically where practical.

---

## 7. Suggested Project Structure

```text
Assets/
├── Game/
│   ├── Core/
│   │   ├── Time/
│   │   ├── Economy/
│   │   ├── Geography/
│   │   ├── Ports/
│   │   ├── Ships/
│   │   ├── Shipyards/
│   │   ├── Construction/
│   │   ├── Navigation/
│   │   ├── Trade/
│   │   ├── Technology/
│   │   └── SaveSystem/
│   ├── Simulation/
│   ├── Presentation/
│   │   ├── Terrain/
│   │   ├── Water/
│   │   ├── Vessels/
│   │   ├── Buildings/
│   │   ├── Equipment/
│   │   ├── Effects/
│   │   └── Animation/
│   ├── UI/
│   │   ├── Shared/
│   │   ├── Desktop/
│   │   └── Mobile/
│   ├── Input/
│   ├── Data/
│   ├── Platform/
│   ├── Editor/
│   └── Tests/
├── AddressableAssets/
└── ThirdParty/
```

Separate assemblies for:

1. Domain and simulation code.
2. Unity presentation.
3. User interface.
4. Platform integrations.
5. Editor and GIS tooling.
6. Tests.

---

## 8. Simulation Architecture

Run the game on a fixed simulation clock independent of rendering.

Suggested simulation layers:

### Strategic Tick

Handles:

- Global economy.
- Commodity prices.
- Long-distance shipping.
- Political events.
- Port competition.
- Technology progression.

### Operational Tick

Handles:

- Port throughput.
- Construction.
- Shipyards.
- Warehousing.
- Route schedules.
- Maintenance.
- Dredging projects.
- Equipment use.

### Local Tick

Handles:

- Vessel manoeuvring.
- Berthing.
- Cargo transfer.
- Cranes.
- Vehicles.
- Locks.
- Local weather restrictions.
- Accidents.

### Render Update

Handles:

- Interpolation.
- Animations.
- Water effects.
- Wakes.
- Visual traffic.
- Construction effects.

Ships crossing oceans should not require continuously active GameObjects. Store them as simulation entities and instantiate visuals only where needed.

Use pooling for:

- Ships.
- Trucks.
- Trains.
- Cargo units.
- Construction machinery.
- Cranes.
- Effects.
- Navigation markers.
- Repeated props.

---

## 9. Geographic Data Pipeline

Build a separate preprocessing pipeline using Python, GDAL, and suitable GIS tools.

Convert source datasets into versioned Unity-ready geographic tiles.

Each tile may contain:

- Land and seabed heightfield.
- Coastline mask.
- Water mask.
- Seabed material.
- River and channel data.
- Climate and biome identifiers.
- Settlement metadata.
- Navigation hazards.
- Source attribution.
- Licensing metadata.

Do not load raw GeoTIFF, NetCDF, or shapefiles during normal gameplay.

Use:

```text
Global DEM and bathymetry
        ↓
GIS preprocessing
        ↓
Multi-resolution geographic tiles
        ↓
Compressed game format
        ↓
Unity streaming system
        ↓
Editable local terrain
```

For detailed port areas:

```text
currentElevation =
    sourceElevation
    + playerTerrainDelta
    + sedimentDelta
    + scenarioDelta
```

Use the same elevation representation for land and seabed.

Save player changes as deltas rather than replacing the original terrain.

---

## 10. Terrain and Seabed Engineering

Terrain modification is a core gameplay system.

The player must be able to:

- Excavate land.
- Reclaim shallow water.
- Create artificial islands.
- Cut canals.
- Dredge channels.
- Deepen rivers.
- Create turning basins.
- Create anchorages.
- Create harbour basins.
- Build spoil-disposal sites.
- Reuse dredged material.
- Stabilise slopes.
- Construct sea walls.
- Build breakwaters.
- Build groynes, levees, revetments, and flood barriers.
- Demolish and replace obsolete infrastructure.

Every project should have:

- Cost.
- Time.
- Labour.
- Equipment.
- Materials.
- Environmental effects.
- Political effects.
- Maintenance.
- Visual construction progress.

Dredging must consider:

- Required depth.
- Required width.
- Vessel draught.
- Under-keel clearance.
- Seabed material.
- Excavated volume.
- Dredger type.
- Disposal or reuse.
- Sedimentation.
- Recurring maintenance.
- Tides.
- Weather.
- Currents.
- Environmental restrictions.

Use custom tiled heightfields.

Suggested detailed cell sizes:

- 4–8 metres in active harbour areas.
- 16–32 metres in nearby regions.
- Coarser resolution globally.

Terrain changes should update only affected tiles and derived systems.

Derived data may include:

- Render meshes.
- Collision.
- Shorelines.
- Water masks.
- Depth contours.
- Navigation grids.
- Sedimentation exposure.
- Construction validity.
- Environmental effects.

Do not rebuild the entire map after a local change.

---

## 11. Water, Weather, and Coastal Conditions

Use visually convincing but computationally bounded water.

Support:

- Tides.
- Tidal windows.
- Waves.
- Swell.
- Wind.
- Storms.
- Fog.
- Ice where appropriate.
- River currents.
- Flooding.
- Storm surge.
- Sedimentation.
- Coastal erosion.
- Sea-level change in long campaigns.

Do not implement full computational fluid dynamics.

Represent:

- Currents.
- Tides.
- Sediment movement.
- Wave exposure.
- Flood risk.

as simulation fields, with separate visual effects.

Ships should react according to:

- Size.
- Hull form.
- Draught.
- Power.
- Stability.
- Seakeeping.
- Weather limits.

---

## 12. Maritime Navigation

Do not rely solely on Unity NavMesh.

Navigation must account for:

- Water depth.
- Vessel draught.
- Under-keel clearance.
- Channel width.
- Vessel beam.
- Turning radius.
- Tides.
- Currents.
- Locks.
- Bridges.
- One-way traffic.
- Traffic separation.
- Berth geometry.
- Tug requirements.
- Weather restrictions.

Use hierarchical routing:

1. Global route graph.
2. Regional maritime graph.
3. Local navigable-water grid or graph.
4. Precise harbour manoeuvring path.

Open-ocean travel may be abstracted.

Harbour entry, turning, berthing, lock transit, and departure should be locally simulated.

Ships must not pass through areas that are:

- Too shallow.
- Too narrow.
- Too sharply curved.
- Obstructed.
- Restricted.
- Closed by weather or tide.

---

## 13. Historical Eras

Support progression from approximately 1600 to the present day.

### 1600–1750: Age of Sail

- Wooden sailing ships.
- Natural harbours.
- Simple quays.
- Manual handling.
- Tide and wind dependence.
- Limited dredging.

### 1750–1850: Early Industrialisation

- Early steam.
- Improved docks and canals.
- Mechanised pumps.
- Larger shipyards.
- Warehousing.

### 1850–1914: Steam and Empire

- Iron and steel hulls.
- Rail-connected ports.
- Steam cranes.
- Dry docks.
- Refrigerated cargo.
- Telegraph logistics.

### 1914–1955: Oil, War, and Mass Industry

- Diesel propulsion.
- Tankers.
- Bulk carriers.
- Oil terminals.
- Large industrial shipyards.
- Wartime disruption and reconstruction.

### 1955–1990: Container Revolution

- Container ships.
- Container terminals.
- Roll-on/roll-off.
- Intermodal logistics.
- Large-scale land reclamation.
- Deeper channels.

### 1990–Present: Global Megaports

- Ultra-large container ships.
- Automated terminals.
- Digital logistics.
- LNG and specialist vessels.
- Cruise terminals.
- Environmental regulation.
- Alternative fuels.
- Climate resilience.

Technology progression should depend on:

- Date.
- Research.
- Industrial capacity.
- Workforce skills.
- Materials.
- Trade links.
- Political conditions.

Allow:

- Historical progression.
- Start in any era.
- Accelerated progression.
- Plausible alternate history.
- Modern sandbox.

---

## 14. Port Construction

Allow modular, curved, and freeform construction.

Infrastructure should include:

- Quays.
- Wharves.
- Piers.
- Jetties.
- Breakwaters.
- Sea walls.
- Harbour entrances.
- Docks.
- Enclosed basins.
- Locks.
- Slipways.
- Dry docks.
- Floating docks.
- Shipbuilding berths.
- Warehouses.
- Granaries.
- Cold stores.
- Coal bunkers.
- Fuel depots.
- Tank farms.
- Container yards.
- Bulk terminals.
- Grain terminals.
- Oil and LNG terminals.
- Passenger terminals.
- Fishing harbours.
- Customs facilities.
- Pilot stations.
- Lighthouses.
- Buoys.
- Tug facilities.
- Salvage facilities.
- Emergency services.
- Roads.
- Railways.
- Utilities.
- Drainage.
- Power.
- Communications.

Infrastructure must interact physically with ships.

Ships should visibly:

- Approach.
- Queue.
- Take pilots.
- Use tugs.
- Enter locks.
- Turn.
- Berth.
- Load.
- Unload.
- Depart.

---

## 15. Light Engineering and Customisation

Provide light but meaningful engineering for:

- Ships.
- Buildings.
- Cranes.
- Dredgers.
- Tugs.
- Terminal equipment.
- Shipyard machinery.
- Locks.
- Pumps.
- Navigation aids.

The system should sit between cosmetic customisation and full engineering simulation.

Use three interaction levels:

1. Select a proven standard design.
2. Modify a standard design.
3. Create an advanced custom design within constraints.

Standard designs must always remain available.

Every configurable asset should have:

- A base hull, chassis, structure, or building type.
- Compatible modules.
- Adjustable dimensions.
- Power and utility requirements.
- Capital cost.
- Construction time.
- Operating cost.
- Maintenance.
- Reliability.
- Working life.
- Upgrade options.
- Refurbishment options.
- Compatibility warnings.
- Visual preview.

Customisation must create trade-offs, such as:

- Capacity versus cost.
- Reach versus lifting ability.
- Speed versus fuel consumption.
- Automation versus complexity.
- Size versus infrastructure compatibility.
- Specialisation versus flexibility.
- Standardisation versus performance.

Do not require the player to perform detailed professional calculations.

Represent complex engineering through:

- Ratings.
- Constraints.
- Simplified formulas.
- Warnings.
- Compatibility checks.
- Performance previews.

---

## 16. Ship Design and Shipyards

Shipbuilding is a major game system.

Shipyards may contain:

- Timber storage.
- Steel storage.
- Ropeworks.
- Sail lofts.
- Engine workshops.
- Boiler workshops.
- Fabrication halls.
- Slipways.
- Dry docks.
- Outfitting quays.
- Design offices.
- Testing facilities.
- Repair yards.
- Conversion facilities.
- Training and apprenticeship systems.

The ship designer should support:

- Purpose.
- Hull form.
- Length.
- Beam.
- Draught.
- Hull depth.
- Construction material.
- Propulsion type.
- Engine power.
- Number of propulsion units.
- Fuel.
- Cargo layout.
- Cargo-handling gear.
- Crew accommodation.
- Range.
- Navigation equipment.
- Safety systems.
- Manoeuvring equipment.
- Bow and stern configuration.
- Specialist modules.

Possible modules include:

- Cargo holds.
- Passenger areas.
- Tanks.
- Refrigerated spaces.
- Container bays.
- Vehicle decks.
- Ship-mounted cranes.
- Pumps.
- Reinforced decks.
- Ice strengthening.
- Additional fuel.
- Ballast systems.
- Bow thrusters.
- Firefighting equipment.
- Workshops.

The design system should estimate:

- Displacement.
- Deadweight.
- Cargo capacity.
- Speed.
- Range.
- Fuel use.
- Stability.
- Seakeeping.
- Manoeuvrability.
- Crew.
- Build cost.
- Build time.
- Maintenance.
- Reliability.
- Required berth length.
- Required channel depth.
- Required turning basin.
- Dry-dock compatibility.

Design outcomes may be:

- Valid and efficient.
- Valid but compromised.
- Valid under restrictions.
- Invalid.

Reasons for invalidity may include:

- Stability.
- Structure.
- Power.
- Geometry.
- Range.
- Shipyard limits.

Shipyard constraints include:

- Slipway length.
- Dry-dock length.
- Dock width.
- Gate width.
- Water depth.
- Crane capacity.
- Fabrication-hall size.
- Materials.
- Engine-building capability.
- Workforce skills.
- Outfitting capacity.

Allow players to:

- Build ships for their fleet.
- Sell ships.
- Repair ships.
- Refit ships.
- Convert ships.
- Licence designs.
- Create named ship classes.
- Improve successive variants.

Ship types should include:

- Sailing merchant ships.
- Coastal traders.
- Packet ships.
- Steamships.
- Ferries.
- Liners.
- Fishing vessels.
- Tugs.
- Dredgers.
- Salvage vessels.
- General cargo ships.
- Refrigerated ships.
- Tankers.
- Bulk carriers.
- Container ships.
- Ro-ro ships.
- Car carriers.
- LNG and LPG carriers.
- Heavy-lift vessels.
- Offshore support vessels.
- Cruise ships.
- Barges.
- Inland vessels.

---

## 17. Building Customisation

Port buildings should use configurable templates rather than only fixed prefabs.

Allow adjustment of:

- Footprint.
- Height.
- Number of bays.
- Structural material.
- Floor loading.
- Doors and access points.
- Internal storage layout.
- Rail access.
- Road access.
- Utility connections.
- Fire protection.
- Weather protection.
- Automation.
- Architectural style.
- Expansion capacity.

Applicable buildings include:

- Warehouses.
- Transit sheds.
- Cold stores.
- Grain silos.
- Workshops.
- Fabrication halls.
- Engine works.
- Offices.
- Customs buildings.
- Passenger terminals.
- Container freight stations.
- Maintenance depots.
- Power stations.
- Pumping stations.

The system should calculate:

- Storage.
- Throughput.
- Vehicle access.
- Labour.
- Power.
- Cost.
- Maintenance.
- Fire risk.
- Accident risk.
- Expansion potential.

Allow reusable templates and expansion of existing buildings.

Visual appearance should reflect:

- Dimensions.
- Materials.
- Modules.
- Historical era.

---

## 18. Crane Engineering

Cranes should be configurable from base types.

Crane types include:

- Manual derricks.
- Fixed quay cranes.
- Rail-mounted cranes.
- Portal cranes.
- Gantry cranes.
- Shipyard cranes.
- Floating cranes.
- Container gantry cranes.
- Mobile harbour cranes.
- Bulk unloaders.
- Grain elevators.
- Pipeline loading arms.

Configurable characteristics include:

- Lifting capacity.
- Working radius.
- Height.
- Hoist speed.
- Slewing speed.
- Travel speed.
- Rail gauge.
- Footprint.
- Power source.
- Cargo attachment.
- Automation.
- Weather limits.
- Operator requirements.

Attachments include:

- Hooks.
- Slings.
- Grabs.
- Magnets.
- Container spreaders.
- Timber grabs.
- Coal buckets.
- Grain equipment.
- Heavy-lift beams.

Trade-offs include:

- Greater reach reduces lifting capacity.
- Faster operation increases power use and maintenance.
- Larger cranes require stronger foundations.
- Rail-mounted cranes require suitable track.
- Specialist cranes perform poorly outside their designed cargo.
- Automated cranes require reliable power, communications, and skilled maintenance.

Show crane envelopes and foundation requirements during placement.

---

## 19. Dredgers and Marine Equipment

Allow customisation of:

- Dredgers.
- Tugs.
- Pilot vessels.
- Salvage vessels.
- Floating cranes.
- Barges.
- Mooring systems.
- Buoys.
- Navigation aids.
- Pumps.
- Lock machinery.

Dredger configuration includes:

- Type.
- Maximum depth.
- Production rate.
- Material suitability.
- Hopper capacity.
- Discharge method.
- Fuel use.
- Weather tolerance.
- Manoeuvrability.

Different dredgers should perform differently in:

- Mud.
- Sand.
- Gravel.
- Clay.
- Rock.
- Confined basins.
- Open water.
- Narrow rivers.

Do not provide a universal dredging tool.

---

## 20. Terminal Equipment

Allow players to configure equipment systems rather than micromanaging every individual unit.

Examples include:

- Forklift fleets.
- Straddle carriers.
- Terminal tractors.
- Reach stackers.
- Automated guided vehicles.
- Conveyors.
- Pipelines.
- Pumps.
- Rail loaders.
- Grain elevators.
- Warehouse handling systems.
- Passenger boarding systems.

Players choose:

- Equipment type.
- Fleet size.
- Capacity.
- Power source.
- Automation.
- Maintenance standard.
- Operating pattern.

Terminal performance should emerge from the complete handling chain.

A faster quay crane should not improve throughput when the bottleneck is:

- Storage.
- Gates.
- Roads.
- Railways.
- Internal transport.
- Labour.
- Power.
- Customs.

---

## 21. Infrastructure Compatibility

Custom assets must interact with port geometry and infrastructure.

Examples:

- A crane exceeds quay load capacity.
- A warehouse lacks road access.
- A ship is too deep for a channel.
- A dredger cannot manoeuvre in confined water.
- A gantry obstructs rail clearance.
- A building exceeds reclaimed-ground capacity.
- A shipyard module requires deeper foundations.
- Automation exceeds electrical supply.
- A ship is too wide for a lock.
- A berth is too short.
- A turning basin is too small.

Provide engineering overlays for:

- Ground strength.
- Structural load capacity.
- Electrical capacity.
- Water supply.
- Rail clearance.
- Road access.
- Crane envelopes.
- Vessel clearances.
- Equipment conflicts.
- Maintenance access.
- Expansion space.

---

## 22. Blueprints and Standardisation

Allow reusable blueprints for:

- Ship classes.
- Warehouses.
- Crane models.
- Terminal layouts.
- Equipment packages.
- Shipyard production series.

Repeated use of proven blueprints should reduce:

- Design cost.
- Construction time.
- Training needs.
- Spare-parts complexity.
- Maintenance costs.

Excessive one-off customisation should increase:

- Procurement complexity.
- Training burden.
- Spare-parts inventory.
- Maintenance cost.
- Reliability risk.

This creates a strategic choice between:

- Standardised fleets and facilities.
- Specialised high-performance assets.

---

## 23. Shipping and Trade Simulation

Create a dynamic world economy.

Cargo categories include:

- Food.
- Timber.
- Textiles.
- Manufactured goods.
- Coal.
- Iron ore.
- Grain.
- Oil.
- Chemicals.
- Vehicles.
- Machinery.
- Containers.
- Refrigerated goods.
- Passengers.
- Mail.
- Military supplies where enabled.
- Oversized cargo.

Production and demand vary by:

- Region.
- Population.
- Industry.
- Technology.
- Season.
- War.
- Politics.
- Commodity prices.
- Infrastructure.
- Competing ports.
- Shipping costs.
- Transit time.

The player manages:

- Shipping lines.
- Schedules.
- Chartering.
- Freight contracts.
- Port calls.
- Transshipment.
- Warehousing.
- Inventory.
- Rail and road links.
- Customs.
- Tariffs.
- Insurance.
- Fuel.
- Provisions.
- Crewing.
- Maintenance.
- Congestion.
- Demurrage.
- Pilotage.
- Tugs.

Ports compete based on:

- Geography.
- Channel depth.
- Berth availability.
- Handling speed.
- Cost.
- Reliability.
- Hinterland links.
- Storage.
- Customs efficiency.
- Political stability.
- Labour relations.
- Specialisation.

AI shipping companies should select routes and ports economically rather than following fixed scripts.

---

## 24. Port Operations and Maritime Services

Support:

- Pilotage.
- Tug assistance.
- Mooring.
- Dredging.
- Hydrographic surveying.
- Icebreaking.
- Salvage.
- Search and rescue.
- Firefighting.
- Pollution response.

Accidents may result from:

- Grounding.
- Collision.
- Structural failure.
- Fire.
- Poor maintenance.
- Inadequate navigation aids.
- Congestion.
- Weather.
- Human error.

Risks should be visible and manageable.

Avoid arbitrary disasters.

---

## 25. Politics, Society, and Environment

Port development should affect surrounding settlements and governments.

Include:

- Land ownership.
- Permits.
- Customs.
- Local and national government.
- Naval interests.
- Labour supply.
- Dockworker unions.
- Housing.
- Urban growth.
- Pollution.
- Noise.
- Habitat destruction.
- Fisheries.
- Heritage.
- Public approval.
- Environmental assessments.
- Carbon regulation.
- Emissions controls.
- Climate adaptation.

Keep political systems understandable and subordinate to maritime gameplay.

---

## 26. Graphics and Presentation

Graphics are a central requirement.

Use a high-quality, readable, realistic style rather than abstract board-game visuals.

Priorities:

- Convincing coastlines.
- High-quality water.
- Bathymetric visualisation.
- Waves.
- Wakes.
- Foam.
- Tides.
- Weather.
- Ships sitting at credible draught.
- Animated cranes.
- Animated dockworkers.
- Vehicles.
- Trains.
- Dredgers.
- Locks.
- Shipyards.
- Visible cargo movement.
- Era-appropriate buildings and equipment.
- Day and night.
- Seasonal effects.
- Construction animations.
- Underwater overlays.
- Depth overlays.
- Sediment overlays.
- Current overlays.
- Navigation overlays.

Allow smooth movement between:

- Global view.
- Regional view.
- Harbour view.
- Close-up operational view.

---

## 27. Rendering Profiles

### Mobile Low

- Simplified water shader.
- No planar reflections.
- Limited wakes.
- Reduced foam.
- Short shadows.
- Low wave complexity.
- Reduced vessel density.

### Mobile High

- Better wakes.
- Improved foam.
- More active port detail.
- Higher quality lighting.
- More visible cargo and machinery.

### Desktop

- Longer view distance.
- Better reflections.
- Higher terrain resolution.
- Denser port activity.
- More detailed ships.
- Better weather.
- Higher wave quality.
- 60 FPS target on appropriate hardware.

Core simulation results must remain identical across quality levels.

Only visual detail and update frequency may change.

---

## 28. Mobile Controls

Treat mobile as a primary interface.

Support:

- One-finger pan.
- Pinch zoom.
- Two-finger rotate.
- Tap select.
- Long-press context actions.
- Touch terrain brushes.
- Placement handles.
- Numeric precision controls.
- Undo.
- Redo.
- Large touch targets.
- Collapsible panels.
- Safe-area support.
- Landscape gameplay.

Do not require:

- Keyboard modifiers.
- Pixel-perfect dragging.
- Dense desktop-style windows.

Detailed port engineering should remain possible on a phone, though tablets and desktops may be more comfortable.

---

## 29. Desktop Controls

Support:

- Mouse and keyboard.
- Configurable bindings.
- Windowed mode.
- Fullscreen.
- Multiple resolutions.
- Scalable UI.
- High-density information panels.
- Optional pause on focus loss.
- Linux-standard save and configuration locations.

Do not depend on Windows-only middleware.

---

## 30. User Interface and Overlays

Required overlays include:

- Bathymetry.
- Elevation.
- Seabed composition.
- Tidal range.
- Currents.
- Wave exposure.
- Sedimentation.
- Navigable depth.
- Draught clearance.
- Channel width.
- Turning radius.
- Cargo flow.
- Congestion.
- Berth occupancy.
- Storage capacity.
- Rail throughput.
- Road throughput.
- Construction materials.
- Maintenance condition.
- Environmental impact.
- Profitability.
- Trade demand.
- Historical comparison.
- Ground strength.
- Structural capacity.
- Electrical supply.
- Maintenance access.

Construction tools should show:

- Excavation volume.
- Fill volume.
- Dredging volume.
- Cost.
- Construction time.
- Equipment needs.
- Maximum vessel dimensions.
- Sedimentation.
- Wave protection.
- Environmental effects.
- Bottlenecks.

Engineering interfaces should use:

- Sliders.
- Module slots.
- Presets.
- Visual previews.
- Immediate warnings.
- Comparison panels.

Provide advanced statistics for players who want more detail.

---

## 31. Ship Representation

Separate ship simulation from visuals.

Authoritative ship state includes:

- Design.
- Dimensions.
- Draught.
- Displacement.
- Cargo.
- Fuel.
- Condition.
- Crew.
- Route.
- Orders.
- Ownership.
- Construction history.
- Economic state.

Visual GameObjects should subscribe to simulation state.

Use scalable ship presentation:

- Strategic icon.
- Regional low-detail mesh.
- Local detailed mesh.
- Close-up animated model.

Allow interchangeable visual modules for:

- Hulls.
- Superstructures.
- Masts.
- Funnels.
- Cranes.
- Cargo.
- Containers.
- Specialist equipment.

---

## 32. Construction System

Construction should happen in stages.

Suggested stages:

1. Survey.
2. Design.
3. Site preparation.
4. Material delivery.
5. Foundations or earthworks.
6. Main construction.
7. Equipment installation.
8. Testing.
9. Commissioning.

Construction projects should track:

- Materials.
- Labour.
- Machinery.
- Budget.
- Schedule.
- Access.
- Weather sensitivity.
- Visible progress.

Structures must interact with terrain and logistics.

Examples:

- A quay requires supporting ground.
- A breakwater changes wave exposure.
- Reclamation requires fill.
- A dry dock requires pumping.
- A terminal requires road or rail access.
- A crane requires adequate foundations.
- A channel requires sufficient depth and width.

---

## 33. Save System

Use a versioned save format.

Separate:

- Campaign metadata.
- Simulation state.
- Geographic modification deltas.
- Player settings.
- Platform metadata.

Support:

- Autosaves.
- Rotating backups.
- Save migration.
- Corruption detection.
- Compression.
- Shared logical format across Android and Linux.
- Optional cloud saves later.

Do not serialise Unity scene objects as the main save architecture.

---

## 34. Performance Rules

Set explicit budgets for:

- Active GameObjects.
- Draw calls.
- Visible ships.
- Animated cargo units.
- Terrain memory.
- Texture memory.
- Simulation entities.
- Navigation recalculation.
- Save size.
- Initial download.
- Runtime downloads.

Use:

- Pooling.
- GPU instancing.
- LOD.
- Occlusion where useful.
- Aggregated simulation.
- Incremental recalculation.
- Async loading.
- Data-oriented processing where justified.

Do not use DOTS or ECS everywhere by default.

Use it only where profiling shows a clear benefit.

---

## 35. Game Modes

Include:

### Global Sandbox

Choose any suitable coastal location and starting era.

### Historical Scenarios

Develop real or historically inspired ports under era-specific constraints.

### Company Mode

Operate shipping lines, terminals, and shipyards across multiple ports.

### Port Authority Mode

Develop infrastructure and attract independent shipping companies.

### Integrated Tycoon Mode

Control ports, terminals, fleets, and shipyards.

### Creative Mode

Unlimited money, unrestricted terrain editing, and all technology.

---

## 36. Modding and Extensibility

Use data-driven definitions.

Allow modding of:

- Ships.
- Cargoes.
- Industries.
- Buildings.
- Equipment.
- Technologies.
- Events.
- Scenarios.
- Maps.
- Economic parameters.
- Visual assets.
- Languages.
- Eras.

Allow import of custom terrain and bathymetry.

Keep systems modular so later expansions may include:

- Naval gameplay.
- Fishing.
- Offshore energy.
- Canals.
- River transport.
- Passenger transport.
- Climate scenarios.
- Multiplayer or shared economies.

---

## 37. Initial Vertical Slice

Do not begin with the entire global historical game.

Build one polished vertical slice with:

- One real coastal region.
- Approximately 10–15 kilometres of detailed coastline.
- One historical period.
- Real terrain and bathymetry.
- Editable land and seabed.
- Excavation.
- Dredging.
- Land reclamation.
- Quays.
- Breakwaters.
- Roads or rail.
- Navigable-depth calculations.
- Tide-adjusted draught clearance.
- Five to eight ship classes.
- One functioning shipyard.
- Ship design and construction.
- Basic crane customisation.
- Basic warehouse customisation.
- Basic dredger selection.
- Four or five cargo types.
- AI industries and settlements.
- Vessel arrival.
- Harbour entry.
- Berthing.
- Cargo loading and unloading.
- Basic weather.
- Basic sedimentation.
- Android controls.
- Ubuntu controls.
- Save and load.
- Three visual-quality profiles.
- Performance instrumentation.

Preferred starting era:

- **1850–1910** for shipbuilding, rail, steam, industrial growth, and visually strong progression.

Alternative:

- **1955–1980** for containerisation and more recognisable logistics.

The first prototype should prove the loop:

1. Import real terrain and bathymetry.
2. Survey the coast.
3. Dredge a channel.
4. Reclaim land.
5. Build a quay.
6. Build or configure a ship.
7. Navigate it into port.
8. Load and unload cargo.
9. Earn revenue.
10. Expand.

---

## 38. Feature Classification

For every proposed feature, label it as one of:

- Vertical-slice requirement.
- Full-release requirement.
- Post-release expansion.
- Experimental feature.

For every implementation task:

1. State the player-facing objective.
2. Define authoritative data.
3. Define Unity presentation.
4. Define mobile controls.
5. Define desktop controls.
6. Define save requirements.
7. Define performance limits.
8. Define tests.
9. Define failure states.
10. State the feature classification.

---

## 39. Coding Rules

Before producing large amounts of code:

- Establish data ownership.
- Define interfaces.
- Define module boundaries.
- Define save behaviour.
- Define test strategy.

When producing code:

- Specify the file path.
- Include namespaces.
- Include assembly references.
- Avoid deprecated Unity APIs.
- Avoid hidden package dependencies.
- Add concise comments only when necessary.
- Provide deterministic tests for simulation logic.
- Include setup instructions.
- State required Unity packages.
- Keep implementations compilable and narrowly scoped.
- Keep Android and Ubuntu compatibility unless explicitly editor-only.

---

## 40. Required First Response

Before writing implementation code, produce:

1. Recommended Unity packages.
2. Assembly and namespace structure.
3. Core simulation data model.
4. Geographic tile format.
5. Terrain-modification representation.
6. Maritime navigation approach.
7. Save architecture.
8. Android performance budget.
9. Ubuntu performance budget.
10. Vertical-slice milestones.
11. Ten highest technical risks.
12. Recommendation between 1850–1910 and 1955–1980.
13. The first prototype to implement.
14. Feature classification for the initial systems.

Then proceed incrementally.

Prioritise a runnable vertical slice over broad but shallow feature coverage. Ensure that you commit regularly and keep notes so that others can follow progress. 

Fan out sub-agents and have sub-agents tackle each one individually so that the game is utterly perfect. You should /loop on each item and have a separate sub-agent check it visually to ensure it looks triple A. That separate sub-agent should be a really harsh critic, and if it doesn't look triple A, it should keep going.

