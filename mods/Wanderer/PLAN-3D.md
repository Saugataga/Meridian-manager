# Wanderer 3D: the plan

Research behind it (4 reports, with code sketches and sources), in the session scratchpad:
`C:\Users\Saugat\AppData\Local\Temp\claude\s\962676428905\scratchpad\research\`
1-feasibility.md, 2-world-rendering.md, 3-strategy-map-design.md, 4-walking-interaction.md

## What we found

- **3D works.**
  - The game is Godot 4.7 mono.
  - 3D is compiled in on PC and in the APK: meshes, MultiMesh, lights, glTF loading, Jolt.
- **The renderer is Compatibility everywhere** (OpenGL 3.3 on PC, GLES3 on the phone).
  - It can do: one shadowed sun, fog, glow, tonemap, decals, simple SSAO.
  - It can't do: GI, volumetric fog or screen-space reflections.
  - So the look is stylized low-poly with flat shading, vertex colours, baked shading, fog and a toon light. That is exactly the rival's look, and it suits the game.
- **Hosting the 3D view.**
  - The 3D view goes in a SubViewport inside the Map tab, shown through a TextureRect sized in real pixels. A stretched container would blur it.
  - The game's dialogs and panels stay on top unchanged.
  - Labels, cards and menus stay 2D Controls in the game's theme, placed from 3D.
- **Assets.**
  - Everything can be generated in code at runtime, as Wanderer is today.
  - .glb files can be loaded at runtime if we want a CC0 character body.
  - Mod.targets has to learn to ship data files.
- **The rival mod is not public.** It's shared in the game's Discord.
  - Its labels are the game's own tooltip facts: "Backwater 17: 1.2k stones" is the purse, "Easy prey" is the threat compared with your realm, and "Sealed: opens year 343" is the next opening.
  - It looks like one zoom level with always-on labels and nothing to click. We beat it on usefulness as well as looks.
- **Why our walking looks bad.**
  - You move about 14 body heights a second, where a real walk is under 1.
  - The legs cycle at about 12 Hz, so the figure skates.
  - Places are drawn about 16 m across, although the game spaces them about 230 m apart, so people look huge next to towns and tiny next to the land.
- **The game has no rivers.** Any rivers would be ours alone, generated from our heights and only for show.

## Scale: one rule for everything

- **Units:** 1 unit = 1 m, 1 cell = 17 m, and a person is 1.7 m (today's `WorldScale.Person` 0.1 cell).
- **Places:**
  - One square inside a place is 2 m.
  - Towns, sects and clans are about 82 m across, wild places about 134 m, cities 140–160 m.
  - The places drawn on the map ARE their walkable layouts, square for square.
- **Nature:** trees are 7–16 m, about 2.2x today. Peaks are 250–500 m. The world is about 5 km.
- **Buildings:** houses are 6×4 m with a 5 m ridge. A five-tier pagoda is about 22 m.
- **Walking speed is only how it looks.** Time is charged by distance (RoadTime), so the months stay the same however fast the walking looks.
  - The gait follows speed: walk, run, a qinggong leap, sword flight.
  - Feet are locked to the ground.

## Zoom levels (one continuous camera)

1. **World**
   - A painted-ink paper map, in the style of Three Kingdoms and CK3.
   - Realm names curve across their land.
   - Map modes colour it.
   - This level is also the phone's fallback.
2. **Region**
   - The 3D low-poly land, with places as models.
   - Labels carry one line of game facts, and the line follows the map mode.
   - The game's caravans, armies, beast tides and demon hosts are banner counters with arrows.
3. **Local**
   - You walk the land in 3D.
   - Dive into a place and its own layout is all around you: people, beasts, gathering, doors.

The pitch rises as you zoom out, like Bannerlord and CK3. Zoom is log-scaled from the whole world down to your shoulder.

## Map modes (all from the game's data)

- **Colour modes:**
  - Realms and kingdoms; Sects and clans; Qi; Dao.
  - Danger and prey: beasts against your realm.
  - Wealth and trade: purses, with caravan flow arrows.
  - Wars and armies.
  - People: kin, friends, enemies.
  - Secrets and openings.
  - Herbs and ores.
  - Demonic and karma.
- **Overlay:** Weather, which sits on any mode.
- **Legacy:** the game's own place kinds.

## On the map itself

- **Hover card:**
  - The game's facts for the place, plus travel time and road hazards (`Terrain.RoadWords`).
  - Names inside it open their own cards, like CK3's.
- **Right-click menu:**
  - Built from the game's own Location actions, about 150 in 7 groups.
  - Actions you can't take stay greyed, with the game's reason.
  - Plus: Travel, Walk there, Set waypoint.
- **Journey preview:** the path with a tick per month, the arrival date, risk colours, ferry fare and waypoints.
- **World events:**
  - Pings, an alert strip and an outliner (people, places, movers).
  - Muting uses the game's own event rules.
- **The road's own encounters:** walk into a mover and the game's meeting with it opens. This is already built in 2D (RoadFolk).
- **Dialogs:** the game's own dialogs and menus stay. No made-up UI.

## Order of work

0. **Quick win, in today's 2D (a few days):**
   - Fix the scale (places at layout size, trees 2.2x).
   - Make the gait follow speed with feet locked to the ground.
   - Show a day dial while walking.
1. **Foundation:**
   - The SubViewport host in the Map tab.
   - The terrain in chunks:
     - Heights in metres, flat-shaded, with vertex colours by ground.
     - Four detail levels with skirts.
     - Built on a worker thread.
   - The sea, with shore foam from our shore field.
   - The camera rig, the sun, fog and tonemap.
   - A 2D/3D toggle: 2D stays as the fallback, and kicks in by itself if 3D fails.
2. **Dressing the land:**
   - Procedural trees, pines, bamboo, rocks, grass and crystals.
   - Placed by `Props.In`, so collision still matches the art, and drawn as MultiMesh per chunk.
   - One wind/season shader: blossom, autumn colour, snow.
   - Generated rivers with bridges and ferries.
   - Roads pressed into the ground.
   - An overlay texture for borders and map modes.
3. **Places as models:**
   - Move the layout code into a shared `Core/PlaceLayout`.
   - A building kit:
     - Curved roofs with upturned eaves; plinths and columns.
     - Ring walls with gate towers; pagodas and arches.
   - Per type:
     - A walled town, and a city with gold roofs on a terrace.
     - A sect on terraces, and a clan compound.
     - Ruins, and a floating secret realm with crystals and a seal.
     - A lava ring for the demon and nether realms.
   - Wealth tier and faction colour.
   - Labels with game facts.
   - **This is where we pass the rival.**
4. **Walking in 3D:**
   - **The character:** a CC0 body (Quaternius) with our own hanfu robe, tinted from the portrait, or fully procedural. Prototype both and show you.
   - **Movement:** Walker's rules carried over (collision, terrain speed, road time), a slope factor, and click-to-move by A*.
   - **Flight:** sword flight with banking and a ribbon trail.
   - **Others on the land:** movers, beasts and their dens in 3D.
5. **The strategy layer:**
   - Map modes and the paper map with curved realm names.
   - The hover card and the right-click menu.
   - The journey preview.
   - Mover counters, pings, alerts and the outliner.
6. **Places in 3D:**
   - Dive in from the map: the place's layout extruded into 3D, with free walking.
   - All of PlaceScene's game hooks kept: talk, fight, gather, rooms, abode, companions, clock, sky.
   - Interiors stay small separate builds behind a short fade.
7. **Phone:**
   - Touch: orbit, pinch, tap-to-walk.
   - Lower settings: 32-cell chunks, no grass, no shadows, render at 0.6–0.75 scale.
   - 2D as the default if it's too slow.

## Budgets

- **PC:** 0.3–1M triangles, under 1000 draw calls, 20–50k trees and props, and one shadowed sun with 2 splits.
- **Phone:** 80–200k triangles, about 150–200 draw calls, 3–8k props, and no shadows, or one cheap split.
- **Both:**
  - Each place is merged into one mesh.
  - MultiMesh per kind per chunk.
  - Shaders warmed up when the tab is built.
  - No per-frame allocations.
  - Rendering paused while the tab is hidden or time is passing.

## Decisions for you

1. **The character:** a CC0 Quaternius body with our robe, or fully generated in code? I'll prototype both and show screenshots.
2. **Rivers:** only for show, since the game has none. Do we want them?
3. **Keeping 2D:** keep it as the fallback and the phone default? (Recommended.)
4. **Step 0 first** (fixing scale and walking in 2D now), or go straight to 3D?

## Look and assets (research round 2: reports 5, 6 and 7)

### Art direction: the blue-green landscape painting style
- **Why the rival looks cheap:** one green everywhere, grey shadows, no air between near and far, and a night that is just dark.
- **What we do instead:**
  - **Colour by height:** ochre at the foot, malachite on the slopes, azurite on the crests.
  - **Coloured light:** shadows go cool violet and the light goes warm.
  - **Mist bands** cut the mountains at their base, so the peaks float.
  - **Glow is rare:** only lantern gold and spirit jade glow, so they mean something.
  - **Night is blue and readable.**
  - **A paper-and-ink frame** around the whole view.
- **Top 10 "wow" features, best impact for the effort first:**
  1. Height-and-slope colouring with the coloured lighting.
  2. Time-of-day lighting with a blue night.
  3. Mist bands and a sea of clouds.
  4. Glowing sect beacons and pagodas.
  5. A post shader: tilt-shift, colour grade, paper grain, dither.
  6. Karst pillars and floating isles.
  7. Motion: wind gusts, cranes, petals, qi motes.
  8. Formation arrays and spirit veins tied to the game's state.
  9. The ink crossfade to the paper map.
  10. Water.
- **Renderer limits and workarounds:**
  - No depth of field: tilt-shift is faked in 2D.
  - No debanding: we dither.
  - No particle trails: trails are ribbon meshes.
  - GPU particles are risky on Android: effects use MultiMesh quads moved in the vertex shader.
- **Labels:** the game's font, with red seal stamps (宗 for sects, 城 for cities). An OFL brush font for big realm names.

### Free assets: what we can ship
- **CC0, safe:**
  - Kenney.
  - KayKit.
  - Quaternius, but only the copies on OpenGameArt and itch. His site moved to a custom licence on 2026-08-28 that bans standalone redistribution.
- **Avoid:**
  - Synty: bans game-creation content and AI.
  - Mixamo: no raw files shipped.
  - Fab Standard: private repos only.
  - Tencent Hunyuan outputs: banned in the EU, UK and South Korea, and outputs must be marked as AI.
  - Sketchfab: CC-BY one-offs in mixed styles.
- **Use:**
  - **People:** Quaternius Universal Base Characters with Universal Animation Library 1 and 2. All CC0, on the same rig, including parkour clips for qinggong.
  - **Beast bases:** Quaternius animals.
  - **Filler nature:** KayKit Forest and Quaternius Ultimate Nature.
  - **Filler props:** Kenney and KayKit, culturally neutral items only (carts, boats, tents, fences).
- **The gap is Chinese architecture.** There's nothing free in our style. The one lead is WizP's "Stylized Asian Village" on itch (free, one palette, glTF). Inspect it first.
- **Making packs match:** every imported mesh goes through one bake step. One colour per face, snapped to our 48-colour palette, one shared shader, flat normals, metre scale, a triangle cap.

### AI models (the 48 GB VPS)
- **Buildings, trees and rocks are not generated by AI.**
  - Crisp upturned eaves, symmetry and footprints that match the layouts square for square come out better from the procedural kit.
  - AI makes soft, lumpy shapes, and decimating them loses the curves.
- **What AI is for:**
  - Concept art that fixes the kit's proportions.
  - Small ornaments: ridge beasts, stone lions, cauldrons, bells, steles, lanterns.
  - Hero landmarks and floating-island undersides.
  - Spirit beasts: fox, crane, tiger, qilin.
  - The robe.
- **Pipeline:**
  - Generators: ComfyUI's built-in nodes for TRELLIS.2 or Pixal3D (MIT). Fallbacks: TripoSG and Step1X-3D.
  - Concept art: Qwen-Image plus Qwen-Image-Edit (Apache-2.0). Then train our own style LoRA on renders of our kit. No civitai "low poly" LoRAs; they look generic.
  - Cleanup: a headless Blender script cleans the mesh, cuts it to budget, merges flat facets, gives each face one colour snapped to the palette, bakes AO and wind weight into vertex colours, and exports .glb with a LOD.
  - Rigging: UniRig or SkinTokens (MIT), with hand fixes.
  - Animation: the Quaternius library (CC0). Sword flight is keyframed by hand. The dragon is a procedural spline body in Godot.
- **Throughput:** about 40–60 candidates an hour, 10–20 usable. People are the bottleneck.
  - Only about 60 of the roughly 150 assets need AI 3D.
  - About 5–8 weeks of Blender work for one person.
  - Thin parts, back sides and silhouettes always need hand fixes.
- **Bookkeeping:** keep `assets.csv` provenance for every asset (source, licence, date).

### What this changes in the order of work
- **New step 0.5, an art test scene, before anything else is built:**
  - One region in the blue-green style, with mist, one sect, one town and the post shader.
  - Shown to the user as screenshots, day and night.
- **Asset work runs alongside the code:**
  - The VPS pipeline starts with the beasts and ornaments.
  - Buildings come from the kit.

## Size and low-end performance

### Download size: target under 10 MB for the whole 3D map
- **Most of the world is made in code at runtime:** terrain, buildings, walls, trees, rocks, mist and water. That costs kilobytes of DLL, not megabytes of files.
- **Generated and pack models:**
  - **Format:** vertex colours only, no textures. One shared palette texture of a few KB serves every model.
  - **Packing:** shipped in our own compact format rather than raw .glb. Positions are 16-bit integers and each face is one palette byte, about 10 bytes per triangle. A 2k-triangle model is about 20 KB, and 60–80 models come to about 1–3 MB.
  - **The body:** one shared character body for everyone, plus only the animation clips we use. About 2–4 MB.
- **Everything goes into one archive file** (or is embedded in the DLL), not hundreds of loose files. The phone's mod sync copies and compares every file on each launch, so the sync should compare size and hash instead of full contents.
- **The budget is enforced in the pipeline:** the Blender script rejects any model over its triangle budget.

### Running on low-end PCs and phones
- **Quality tiers:** High, Medium, Low and 2D. The game picks one by itself from the GPU, RAM and a short first-open benchmark, and you can change it in settings.
  - **High:** shadows, grass, tilt-shift, full view distance.
  - **Medium:** one cheap shadow split, shorter view, no grass.
  - **Low:**
    - **Lighting:** no shadows; blob shadows under buildings instead.
    - **Detail:** the lowest LODs; fewer people and props.
    - **Display:** 30 fps, render at 0.6–0.75 resolution.
  - **2D:** today's map, which always works.
- **Draw calls stay low:**
  - **Instancing:** thousands of trees are one MultiMesh per kind per chunk.
  - **Places:** each place is merged into one mesh.
  - **Materials:** one shared material for all props.
- **Distance:**
  - Every model has 2–3 LODs (made in the Blender step), and far trees and buildings become billboards.
  - Visibility ranges per kind.
  - Fog hides the far edge.
- **Streaming:**
  - Only chunks near the camera are built, on a worker thread, a few per frame.
  - Far chunks are freed.
  - Memory has a hard cap.
- **People:**
  - Full skeletons only for the nearest ~20.
  - Others are cheap vertex-animated instances.
  - Low tier shows fewer.
- **No idle cost:**
  - The 3D view renders only when something changes or the camera moves.
  - It pauses while the game passes time, while a dialog is open and when the tab is hidden.
- **No hitches:**
  - Shaders warm up while the tab is built.
  - No allocations per frame.
- **Measured, not guessed:**
  - A debug overlay shows fps, draw calls, triangles and VRAM, read from the engine.
  - Each tier is tested on a low-end profile and on the phone, and must stay within its budget before shipping.

## Terrain (research round 3, 2026-12-12)

Reports: scratchpad research/8-terrain-techniques.md, 9-game-terrain-case-studies.md, 10-map-to-terrain.md,
11-lowpoly-terrain-render.md (every claim has its source link there).

### What went wrong in the first test
- Mountain height was the 2D map's shading ridge noise (features ~50 m) scaled to 420 m on an 8.5 m grid:
  neighbouring points hundreds of metres apart in height = vertical walls.
- Final heights were blended between ground types: a 300 m jump over a narrow blend is a wall. A walkable
  35° ramp for 300 m needs 400+ m of run.
- At 2 vertices per 17 m cell nothing shorter than ~40 m can be shown; finer noise octaves only make spikes
  and "triangle confetti".

### Principles taken from the research
- The game's coarse height is the shape; noise only adds mid-scale detail (50-800 m) and must not replace it.
- Ground types blend their *character* (noise style, roughness), never final heights.
- Mountains rise with distance inside the mountain region, highest along its spine (Red Blob mapgen4's
  t = B/(A+B) with a distance transform): wide regions become massifs, narrow ones ridges, peaks far from edges.
- Shipped strategy maps exaggerate height on purpose (EU5's relief is roughly 8x true scale by our
  arithmetic; CK3 kept mountains "larger than real" because real scale "appears as noise" when zoomed).
  For us: about 2-3x near the ground, more at far zoom, flattening into a paper map at the farthest.
- Iconic mountains are stamped, not only noised (EU5 builds its ranges from 5 authored peak shapes):
  we author 6-10 Chinese peak stamps (Huangshan granite spires, Guilin karst towers, Zhangjiajie pillars,
  terraced hills, a sect's sacred peak).
- Hard features are carved last, in order, each protecting the ones before: coast, rivers, settlement pads,
  roads. Then a walkability check from every town.
- Impassable is decided at build time (cliff bands are kept on purpose), with passes left open; elsewhere
  slopes are clamped to walkable.

### The pipeline
World level, once per world, on the 17 m grid (cached):
1. Coast signed distance; distance transform and spine of each mountain/snow/jade region -> range envelope.
2. Rivers: Priority-Flood depression filling (Barnes), flow accumulation, river courses down to the sea; lakes
   at their spill height; valleys along big rivers double as passes.

Region level, a pure function of position (seamless chunks, streamed), 8.5 m grid with a ~150 m border:
3. Smooth bicubic upsample of the coarse height; per-ground height curve; per-ground parameters blurred
   over 2+ cells and domain-warped so borders are not square.
4. Mountains: range envelope x domain-warped ridged noise with a smooth abs (no single-row crease), octaves
   stopping at ~40 m; peak stamps placed along spines.
5. Erosion filter (Rune Skovbo Johansen, 2026, MPL-2.0; C#-portable from the Rust port): branching gullies
   and spurs running downhill, no simulation, per-point so chunk-safe. 3 octaves.
6. Character: rice terraces on hill slopes near villages, karst towers (Worley) on jade ground, mesas on ash.
7. Carving: river valleys, settlement pads (median height of the footprint, smooth skirt or terrace walls),
   roads (A* in a corridor around the game's road, cost rising with slope², grade clamp, cut and fill,
   bridges/fords), coast profile (beach or cliff by ground and slope, shelf into the sea).
8. Slope clamp in two sweeps (walkable), skipping the intended cliff bands.
Estimated cost: 40-90 ms per region on desktop, 200-450 ms on a low-end phone, on the worker thread
(estimates, to be measured).

### Mesh and look
- Pick each square's diagonal from the heights (follow the valley/ridge), jitter vertices by a world hash:
  no confetti, no visible grid.
- Colour from broad fields (ground, height, slope, river, ridge), not per-face noise.
- Baked light into vertex colours on the CPU: sun shadow by horizon sweep, horizon AO, sky term. Works on
  every device; real-time shadows are an extra for High.
- Shadows: the game is Godot 4.7.0, which has a known directional-shadow culling bug (#120457, fixed in 4.7.1).
  Workaround to try: shadow max distance <= camera far, tight near/far, test with a tall box.
- Fog is the strongest readability tool for flat shading (Sable); add outlines that fade with distance.
- Later: shared-vertex mesh with shader-derived facet normals (about 6x fewer vertices), discrete LODs with
  skirts for streaming (Terrain3D and HTerrain are references only: GDExtension cannot ship in a mod on Android).

### Order of work
T1. Range envelope (distance transform + spine) and the smooth-abs ridged mountains, height curves, blurred
    character. Show a real mountain region close up.
T2. Peak stamps (Chinese shapes) and the erosion filter.
T3. Rivers (world level) and valley carving; lakes.
T4. Pads, roads with cut/fill and bridges, coast profile; walkability check.
T5. Mesh: height-led diagonals, jitter, broad-field colour, baked sun/AO. Shadow workaround test.
T6. Chunks and streaming, LODs.
