# #562, #566, #568, #570 — the book's media and pictures: players at every mention, interactive maps, GIFs, external illustrations

> **Brief written 2026-12-27 on `the-st` `24036935` and `the-st-software` `b9c0509`** (host
> `7aecd6e9d21c`), one file, four doors of the map #549. The §0 block was run end to end in a
> throwaway worktree on those shas and the readings it printed are quoted in it (re-taken
> 2026-12-27 after #612 landed on `the-st`; the guide's markdown is unchanged since `1371f3ce`).
> All four tickets are **open and unassigned**; the map's other open tickets are
> #567 (blocked by #566), #576 (blocked by #562) and #577 (the closing sweep). Each body names
> this file.

| ticket | the door | the state on `24036935` / `b9c0509` |
|---|---|---|
| **#562** | the book's sound: a player at every mention; chapter 13 rewritten from the catalogue | unblocked. All 29 clips and `audio/catalogue.json` are in `guide/audio/`; the book carries **3** players (chapter 13 only, the three old recordings); **no** `::audio{…}` directive is used yet; chapter 13, chapter 15 and the guide README still describe "three clips recorded in the emulator" |
| **#566** | interactive maps: one-screen-width figure opening a 1:1 scrollable pane | unblocked. `guide/maps/level_{0..3}.{png,svg,json}` exist from #564 and **no chapter names them**; the builder has the `::name{}` hook and asset inlining but no viewer script; chapter 8's paragraph to replace is at lines 104–107, chapter 3 is free |
| **#568** | animations as GIFs: a GIF writer in the tree, one GIF per animation the book names | unblocked. The 49 frame lists / 215 frame references / 132 distinct frames are in `tools/levels.json`; `entity_frames.bin` (86 016 B) and the palettes are in `project/body/assets/raw/`; **no GIF writer exists** in `src/`; the builder already inlines `.gif` as `image/gif` and the check validates the GIF signature |
| **#570** | external illustrations: box, manual, disk, period screenshots — embedded, credited, with a sources record | unblocked. Nothing under `guide/img/` is external; no credits chapter; `revivals/README.md` and the repo's non-negotiable 1 say no artwork in git; a source inventory is in `docs/research/st-software-sources.md` and the media-row schema in `media/manifest/README.md` |

## 0. Setup — the shared verification (run it once per worktree, as it stands)

Replace `N-something` with the ticket's own branch name; three of the four also edit the guide
in a `the-st-software` worktree (never the shared clone — its hourly `SNAPSHOT` runs `git add -A`).

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-N; mkdir -p "$TMPDIR"

# the-st: build, corpus links, vendor tree (fetched, not tracked; roms/ is tracked — do not copy over it)
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b N-something /opt/data/the-st-wt/N-something origin/main
cd /opt/data/the-st-wt/N-something
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
$H check-guide | grep -cE '^ *ok '            # 52 ok, 0 FAIL
$H check-guide-figures | grep -cE '^ *ok '    # 31 ok, 0 FAIL
$H check-assets | grep -cE '^ *ok '           # 113 ok, 0 FAIL
$H check-sound-render | grep -cE '^ *ok '     # 24 ok, 0 FAIL

# the guide you edit: the-st-software worktree
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b N-something-guide \
    /opt/data/the-st-wt/N-something-guide origin/main
G=/opt/data/the-st-wt/N-something-guide/revivals/rick-dangerous/guide
$CLI guide check "$G" | head -c 430
#   {"ok":true,"verb":"guide","command":"check","file":"rick-dangerous-guide.html","bytes":2810469,
#    "sha256":"608d0666f1b004efed273fa96384e258f47dbbb08546387d2a1e8d16d724ccd2","hrefs":128,"anchors":127,
#    "external":0,"ids":145,"srcs":61,"dataUris":62,"palettes":2,"paletteCells":32,"directives":0,
#    "collapsedLists":0,"bannedTokens":0,"bannedRules":22,"svgs":16,"clean":true,"failures":[]}
$CLI guide build "$G" --out "$TMPDIR/page.html" | head -c 430
#   {"ok":true,...,"bytes":2810469,"sha256":"608d0666...","files":16,"lines":3365,"chapters":17,
#    "images":58,"audioPlayers":3,"assets":62,"downloads":1,"palettes":2,"paletteCells":32,"directives":0,
#    "figures":16,"addressSpans":145,"citationSpans":1,"clean":true,"issues":[]}
sha256sum "$TMPDIR/page.html" "$G/rick-dangerous-guide.html"    # equal today: build reproduces the committed page
```

Expected on `24036935` / `b9c0509` (2026-12-27): `check-guide` **52**, `check-guide-figures` **31**,
`check-assets` **113**, `check-sound-render` **24**; the guide check `clean: true`; the build equal
to the committed page (`608d0666…`, 2 810 469 B). #562 and #570 change only the-st-software (the
the-st worktree is still where `analysis-cli` is built); #566 and #568 change both.

## 1. Shared — what the tree hands you

| fact | where |
|---|---|
| the page is generated, never hand-edited | `analysis-cli guide build <guide-dir>` writes `<guide-dir>/rick-dangerous-guide.html` (or `--out`); commit markdown + page in a `the-st-software` worktree, push `HEAD:main`, rebase on rejection |
| the builder's directives | `Analysis/Guide/GuideMarkdown.cs:601` (`RenderDirective`): `::audio{src=…}` becomes `<p><audio controls preload="metadata" src="data:audio/mpeg;base64,…"></audio></p>` and counts as a player; any other `::name{k=v …}` becomes `<div class="guide-name" data-k="v" …></div>` with **only `src`/`href`** resolved through the asset cache; a `::` left in the page fails `guide check` (`directive-unexpanded`, `GuideCheck.cs:231`) |
| raw HTML is a second hook | `GuideMarkdown.cs:578` (`InlineAttribute`): a raw tag's `src`/`href` is resolved the same way, so `<img src="maps/level_0.svg">` in a chapter inlines the file; external URLs in raw attributes are an issue (`external-url`) |
| the asset cache | `GuideBuilder.cs:92`: a file named twice in the guide is inlined **once** — placing one clip or one map in two chapters costs its bytes once |
| media types | `GuideBuilder.cs:310`: `.png` `.jpg` `.gif` `.mp3` `.wav` `.sndh` `.st` `.svg`; anything else is `application/octet-stream`, which `guide check` accepts only with a gzip or `SNDH` magic (`GuideCheck.cs:396–407`) — **a `.json` cannot be a `src` data URI today** |
| the check's SVG rule | `GuideCheck.cs:247–288`: an **inline** `<svg>` must carry no `href` but `#id`, no `<image>`, no `url(…)`, no webfont. An SVG embedded as `<img src="data:image/svg+xml;…">` is not inline and passes (`image/svg+xml => true`, `GuideCheck.cs:401`) |
| the page's CSS and JS | `Analysis/Guide/GuideTemplate.cs:14` (`Style`) and `:116` (`Script` — the Download button and the sidebar filter). Widths: `.wrap{max-width:960px}`, `img{max-width:100%;image-rendering:pixelated}`, `img.m{max-height:280px}`, `img.atlas{max-height:420px}`, `audio{width:100%;max-width:560px}`. A new viewer's markup/CSS/JS is added **here** (a `the-st` change, with `check-guide` fixture rows in `CheckGuide.cs`) |
| the template's counts | `{audio}` = `<audio>` players built (`GuideBuilder.cs:166`), **not** distinct clips; `{files}`/`{lines}` = chapters with `showTitle` (16 / 3 365 today); `chapters` = 17 |
| banned tokens | `guide/banned-tokens.txt`, **22 rules** matched against the page's visible text including SVG `<text>`: no `the project`, `ticket`, `owner`, `campaign`, `the analysis`, `scratch`, `\bS[1-7]\b`, …; a new caption or credits line is prose and must pass |
| no browser on the host | `guide check` decodes data URIs structurally and says so: **no headless browser, no `decodeAudioData`, no network log** — a witness worded "the browser check decodes" is the structural check + one manual open in the page's own record |

## 2. The four doors, in the order to take them

### A1 — #562, the book's sound (the cheapest: no C# moves)

**The tree today**

| bullet | the tree today |
|---|---|
| the 29 clips and the catalogue | `guide/audio/`: 9 songs (`song-00-mission-1-south-america`, `song-01-…-egypt`, `song-02-…-castle`, `song-03-…-missile-base`, `song-04-epilogue-london`, `song-05-title`, `song-06-game-over`, `song-07-bonus-collected`, `song-27-song-8-object-67`), 17 effect bookings (`effect-09-empty-click`, `effect-11-horizontal-shot`, `effect-12-landing`, `effect-13-jump`, `effect-14-bounce`, `effect-15-climbing`, `effect-16-pickup`, `effect-17-destructible`, `effect-18-bonus-countdown`, `effect-20`…`effect-26`, `effect-28-object-touch`), 3 timer lanes (`timer-08-upshot`, `timer-10-explosion`, `timer-19-death`); `catalogue.json` carries per booking `id kind param name slug clip loop frames seconds replay dynamicCallSites` and the 20 `effectRecords` with `bookedBy` / `referenced` |
| the players today | **3** `<audio>` tags, all raw HTML in `13-sound.md:144,147,150`, of `title-tune.mp3`, `level-1-tune.mp3`, `sound-effects.mp3` — the three recordings; `{audio}` shows 3; no `::audio{…}` anywhere |
| the chapter | `13-sound.md`: `## Asking for a sound: the channel table` (line 49; table "read out" line 67, ids grouped: `0,1,2,3` / `4` / `5` / `6` / `7` / `27` / `8` / `10` / `19` / `9, 11–18, 20–26, 28`); `## The tracker` (86); `## What plays when` (114, table lines 116–134); `## The tunes, and what was measured` (137, the three clips 139–151, the three measured claims 152–171); `## The engine as a file: the SNDH` (174, download at 181–182, the 29-clips paragraph 184–189) |
| the mentions to wire | chapter 13's tables (rows above); chapter 9: `09-the-cast.md:156` (`type_word`'s low seven bits pick the sound), `:203` (sound `0x13`), `:246`, `:286` (pickup), `:288` (sound `0x11`), `:291` (sound `0x12`), `:293` (sound 7); chapter 10: `10-the-player.md:67` (sound `0x0B`), `:71` (empty click 9), `:138–139` (state table), `:204` (sound `0x13`); chapter 6: `06-boot-and-screens.md:120–121` (title, id 5), `:267–269` (the level's music), `:350–355` (tune 6, then the title again) |
| the effect names for ids 20–26, 28 | the catalogue names them `Object touch sound (effect record N)` (`bookedBy` gives the id); which object type carries which id is the `type_word` low seven bits of `object_type_defs` (`project/body/decl/declarations.c`, `struct ObjectTypeDef`, 75 types) — chapter 9's object table has the type names |
| the stale prose | `13-sound.md:139` "Three audio clips, recorded from the game running in the emulator…"; `15-open-questions.md:39–48` (sentence at `43–44`) "the three clips embedded in chapter 13 were recorded…"; `README.md:62–72` the same sentence in "Where the contents come from"; `revivals/README.md` "its audio clips recorded from the game running" |
| a number to reconcile | the catalogue records song 0 as **815 frames / 16.3 s**, chapter 13 (`:157`) says "**814** frames (16.3 seconds)"; title: 2 963 frames / 59.26 s — the matching sentence at `:154` says 2 963 / 59.3. Decide what `frames` counts (ticks rendered vs ticks played) and say which reading stands |

**The asks**

1. **The 29 players in chapter 13.** Rewrite `13-sound.md` from `catalogue.json`: one row per booking
   (9 songs, 17 effect bookings, 3 timer lanes — the channel table's own 29 ids) carrying id, command,
   parameter, what it is, its duration, and `::audio{src=audio/<slug>.mp3}` for the clip; say in one
   sentence that the effect *table* has 20 records of which the 17 effect bookings use params
   `0,1,3..10,12..18` (2, 11, 19 unreferenced — read `effectRecords[].bookedBy`). Keep the three
   measured claims (title loops 2 963 frames / 59.3 s; mission tunes play once; effects are silent
   while a song plays), the state byte, the tracker section and the SNDH download. Replace the
   "three audio clips, recorded…" block with the rendered-set statement; say what happens to the
   three recordings (they stay on disk as the measurement's evidence or are deleted — record which;
   the builder leaves unreferenced files alone and they are not in the page).
2. **A player wherever the book mentions a sound.** Insert `::audio{src=audio/<slug>.mp3}` (with a
   short caption paragraph in the book's voice) at the mentions above — chapter 13's rows, chapter
   9's object-sound sentences, chapter 10's shot / click / death sentences, chapter 6's title and
   mission-tune sentences and the game-over sentence. The asset cache keeps a repeated clip at one
   copy; the **badge** counts players: with a player at every mention `{audio}` will read the
   player count, not 29 — either put the literal `29` in `guide.json`'s badge (`"count": "29"`) or
   keep the placeholder and change the badge text, and say which.
3. **The stale sentences.** Fix `15-open-questions.md:39–48`, `README.md:62–72` ("Where the contents
   come from" — the recordings claim) and `revivals/README.md`'s "audio clips recorded from the game
   running" to the rendered set; the guide build's `audioPlayers`, `assets` and page bytes are
   re-quoted in the record.
4. **The witness.** `grep -c` over the chapters finds each of the catalogue's 29 `slug`s as
   `audio/<slug>.mp3` at least once (**29/29**); `guide build` is `clean: true`, `issues: []`,
   `audioPlayers` quoted; `guide check` is `clean: true` with **0** `external-url`, 0 banned tokens
   over 22 rules; the page rebuilds from the markdown (`sha256sum` equal). Commit the markdown and
   the rebuilt page in the guide worktree; the-st source tree unchanged
   (`git ls-tree -r <base> -- src tools tests '*.sln' | sha256sum` equal) if no builder edit is needed.

### A2 — #566, interactive maps

**The tree today**

| bullet | the tree today |
|---|---|
| the stitched maps | `guide/maps/level_0..3.{png,svg,json}` (from #564, unreferenced by any chapter): bounds 2304×2848 (9 screens, 34 markers, 0 connectors), 2816×2208 (11, 42, 0), 4608×2176 (18, 94, **10** connectors), 2304×1024 (9, 34, 0); sizes PNG 324 015 / 299 025 / 280 218 / 114 849 B, SVG 432 870 / 399 667 / 376 102 / 153 983 B, JSON 7 068 / 8 720 / 20 050 / 7 099 B |
| what the SVG carries | `<svg width="2304" height="2848" viewBox="0 0 2304 2848">` with the PNG as `<image href="data:image/png;base64,…">`, over it the vector layer: screen-boundary labels (`level N`, `screen N`), connector lines and `side, row → target` labels; the PNG alone has outlines and exit/entry glyphs, **no text** |
| the layout JSON | schema `the-st/rick-dangerous/level-layout/1`: `source`, `bounds{width,height}`, `screens[]{index,x,y,width:256,height,tileset}`, `markers[]`, `connectors[]` — the coordinate system a DOM overlay would read (the README `Analysis/Guide/README.md`, "`guide maps`", gives every field) |
| the attach points | chapter 8: `08-the-levels.md:100–102` is the 47-maps picture, **`:104–107` is the paragraph to replace** ("Each box is one screen. A level joins its screens by the exit tables…"); chapter 3: headings at `:33` (Level 1), `:61`, `:92`, `:137` and the 47 `map_NN.png` figures inside them (they stay, all 47) |
| what the builder already gives | the generic `::name{k=v}` div (src/href inlined), raw HTML attributes inlined, the asset cache (a map named in ch 3 and ch 8 costs bytes once), `.wrap` 960 px, `img{max-width:100%;image-rendering:pixelated}` — a 2304–4608 px image is already scaled to the text column by the page's own CSS |
| what it lacks | no viewer script: `GuideTemplate.Script` has only the Download button and the sidebar filter; no directive knows "map" (`::map{…}` would today be a plain `guide-map` div with `data-level`/`data-src`); a `layout=…` value is passed raw (and a `.json` cannot ride a `data:` URI, rule in §1) |
| the byte bill | today 2 810 469 B; the 4 SVGs are 1 362 622 B → ≈1.82 MB base64 (page ≈ 4.6 MB); the 4 PNGs alone 1 018 107 B → ≈1.36 MB base64 (page ≈ 4.2 MB, plus the labels would have to be drawn by script from the JSON) |
| the check on an edited page | `guide check` scans every `src` (must be a data URI that decodes), every `href`, `#anchor` against `ids`, no `http(s)://` in src/href, no inline `<svg>` with `<image>`, no leftover `::`; say what the new markup adds to `srcs`, `dataUris`, `svgs` |

**The asks**

1. **The viewer (`the-st`).** Add the map viewer to the page template: at one screen width (`img`
   in the text column) each level map is shown; clicking/activating it opens the same map at 1:1 in
   a scrollable pane (a dialog or an in-page overlay: `overflow:auto`, the image at its natural
   `bounds` pixels so the SVG's labels and markers read; closes with Esc and a button; focus moves
   in and back; keyboard and touch scroll; no external request; the page remains one file). Prefer
   embedding the **SVG** as an `<img src="data:image/svg+xml;…">` (labels and connectors are already
   drawn in it; the check accepts it and only refuses an inline `<svg>` with `<image>`); the
   alternative — PNG + script-drawn labels from the JSON — costs less bytes and a second drawer;
   pick one and record why. Wire it through the existing hook (a `::map{level=0 src=maps/level_0.svg
   …}` directive recognised by `RenderDirective`, or a raw-HTML class the template script binds);
   add the CSS to `GuideTemplate.Style` and the script to `GuideTemplate.Script`; add `check-guide`
   fixture rows for the new markup (the fixture is `CheckGuide.cs`, the literal page it grades).
2. **The chapters (`the-st-software`).** Replace the paragraph at `08-the-levels.md:104–107` with
   the four maps (one `::map` per level, each with a caption in the book's voice stating the level
   and its bounds/screens), and place the level's map at the head of each of the four level
   sections in `03-walkthrough.md` (lines 33/61/92/137) as the orientation picture before the
   per-screen figures. Keep the 47 per-screen images and `img/maps_contact.png`. The stitched map's
   labels (`level N`, `screen N`, connector rows) are inside the SVG — figure text, so they must
   pass `banned-tokens.txt`.
3. **The witness.** In the rebuilt page: 4 map figures in the text at the column width; the opened
   pane shows the level at natural size and scrolls to every corner (check by hand in a browser —
   the host has none to automate; say so in the record and quote the DOM: `bounds` from the JSON
   against the `<img>`'s naturalWidth/Height = 2304×2848 etc.); `guide check` `clean: true`, 0
   `external`, 0 leftover `::`, the new `srcs`/`dataUris` counts quoted; the 47 `map_NN.png`
   references still present; the-st: `check-guide` and `check-guide-figures` counts re-taken with
   the new rows, `src/TheST.Machine` unmoved (`git diff --stat <base> HEAD -- src/TheST.Machine`
   empty).

### A3 — #568, animations as GIFs

**The tree today**

| bullet | the tree today |
|---|---|
| the animation data | `tools/levels.json` `animations[]`: **49** lists (`name`, `address`, `frames[]{address,index}`, `referenced_by_object_types`), 215 frame references, **132** distinct frames of the 256; singletons 15 (lists of one frame); the longest 33 frames (`anim_list_38B4A`, `anim_list_38BE6`) |
| the sprites | `project/body/assets/raw/entity_frames.bin` 86 016 B = 256 frames × 336 B (32×21, 4 planes per row, one longword per plane); `anim_lists.bin` 1 276 B; `palette_default.bin` / `palette_working.bin` / `palette_alternate.bin` 32 B each (16 words); `levels.json` `palettes.default.words` = the 16 hex words |
| the mask | a sprite pixel is drawn only where the four planes are not all zero (chapter 7 §Sprites, `07-graphics.md:291`) → colour index **0** is transparent: the GIF's transparent index is 0 (palette word 0 = `0000`) |
| the cadence | `patrol_update` (`0x0003F0E0`): `entity->frame_index` +1 per call (`src/statements.c` `0x0003F370`), the pointer chosen `d1 = frame_index & 7; bclr #0; d1 += d1` (`0x0003F40C`–`0x0003F41E`) → 4 distinct frames, each held **2 VBLs = 40 ms** (GIF delay **4 cs**); the patrol lists in the code: walk `anim_list_38856`, ladder `anim_list_3886A`, dying `anim_list_3887E`. Other handlers (player, the scripted `level_script_step`) pick their own lists and step — measure each list's step from its handler, do not assume 40 ms for all |
| the book's named animations | chapter 9: the four families' walk cycles and dying cycles (`09-the-cast.md:189–200`, the sentence at 194–195), the natives, the frame-list paragraph (`:311–312`), the scripted entity `level_script_step` (`:302–313`, type 74); chapter 10: the pistol shot (`:71–72`), the dynamite fuse "eight-frame animation" (`:75`), the death animation (`:137` state table; `:204`), the bonus countdown; chapter 6 the briefing's scripted sprite (`:262–269`); the ticket's list: patrol walk cycles (four families), natives, death, dynamite fuse, pistol shot, bonus countdown, pickups disappearing, briefing script's sprite |
| the static pictures already there | `img/entity_frames.png` (256 frames), `entity_frames_head.png` (frames 0–15 at 4×), `frames_0_79.png`, `frames_80_159.png`, `objects_types.png` — the GIFs complement these |
| the tooling | **no GIF writer** in `src/` (`grep -rn Gif src/` finds only the check's comment/media type): the PNG codec is `Analysis/Assets/Png.cs` (`Png.Write(PictureAsset)`, `Png.Read`), palette `Analysis/Assets/Palette.cs`, asset verbs `assets screen|sprite|tile|sndh|rsc|map` (`AssetsCli.cs`); `check-assets` **113** ok |
| the builder | `.gif` → `image/gif` (`GuideBuilder.cs:310`), the check requires the `GIF8` signature (`GuideCheck.cs` `Decode`), so `![…](img/anim_x.gif){: .m }` inlines with no builder change |
| the witness limits | no headless browser: "decodes in the browser check" is the structural check (signature) + the tree's own decoder rows + one manual open; say so |

**The asks**

1. **The GIF writer (`the-st`).** `Analysis/Assets/Gif.cs`: an animated GIF writer over the tree's
   indexed `PictureAsset` frames — global colour table from the 16 palette words (9-bit 0RGB →
   8-bit RGB, the palette's own conversion), LZW, transparent index 0, per-frame delay in
   centiseconds, NETSCAPE loop 0 (loop forever), no timestamps/comments (deterministic: two runs
   byte-identical). A CLI verb that drives it from the raw assets in a title-agnostic way (an
   option set, e.g. palette file + frame file with a frame size + frame indices/addresses + delay +
   optional integer scale — no title constants, no game addresses inside `src/`), with
   `check-assets` rows: round-trip through the tree's own reader (frame count, palette entries,
   transparent index, delays, loop block, dimensions), and the negative proof (a one-byte
   corruption makes the row red).
2. **The title's GIFs (`the-st-software`).** A generator under `revivals/rick-dangerous/tools/`
   (python3, stdlib only, beside `extract_scenes.py`) that resolves each named animation to its
   frame list(s) in `levels.json` and its handler's cadence, slices the frames out of
   `entity_frames.bin`, and writes `guide/img/anim_<name>.gif` (one per animation named in the
   ticket; ×4 nearest scale if 32×21 is too small on the page — the book's own 4× precedent is
   `entity_frames_head.png`; record the scale in the caption). For the four families the frames
   come from the list plus the family's own base — read the frame arithmetic in `patrol_update`
   (`0x0003F408`–`0x0003F468`, the `0x03F0` offset and the per-family bases) and verify one GIF
   frame-for-frame against `entity_anim_lists` & `entity_sprite_frames` before committing it.
3. **The chapters.** Insert each GIF at its sentence in chapters 9, 10 and 6 (the attach points
   above) with a caption in the book's voice (what it is, the list address is chapter 5's business
   — do not print addresses in 9/10: they are the kind with prose; the captions must pass
   `banned-tokens.txt`). Do not remove the static sheets.
4. **The witness.** Each GIF's frame count and order equals its list (`levels.json` address, the
   indices quoted); palette = the game's (palette words in the record); transparent index 0;
   `guide check` `clean: true` with `dataUris` grown and `data-uri-bad` clean for every GIF; the
   tree's `check-assets` rows counted after the last edit to the check file; the pages rebuilt;
   the-st: `check-guide` / `check-guide-figures` re-taken, `src/TheST.Machine` unmoved.

### A4 — #570, external illustrations

**The tree today**

| bullet | the tree today |
|---|---|
| what is in the guide | every image is decoded from the game data; **no** `img/external/`, no credits chapter; `00-manual.md:19–20` already names its sources in prose (the 1989 manual, the reviews, MobyGames/Wikipedia/DOS Days) with **no URLs** anywhere in the guide |
| the chapters to place pictures in | `00-manual.md` (the printed manual's cover and its controls page — the "Sources" paragraph is at `:19`), `01-the-game.md` (the box front/back, publisher marks), `04-the-disk-and-the-machine.md` (the disk label), and a new credits appendix |
| the guide manifest | `guide/guide.json` `chapters[]` has 17 entries (README + 16); adding an appendix is one entry (`file`, `id`, `kicker`, `nav`, `showTitle`); the sidebar's `{files}`/`{lines}` grow, the two literal badges ("3 chapters for players", "12 chapters inside the machine") do not move; `banned-tokens.txt` 22 rules apply to the appendix too |
| the rights sentences | `revivals/README.md`: "**A revival is the owner's own record** … the guide's images decoded from the body image, its audio clips recorded from the game running … the catalogue's no-binary rule is about the catalogue rows" — the line the owner's ruling amends; the repo-level `README.md:37` non-negotiable 1 ("**No copyrighted binary, scan or artwork in git.** Facts, summaries, OCR text and hashes only.") contradicts the exception unless a narrow clause is added there too |
| the source inventory | `docs/research/st-software-sources.md` (table of hosts: Atari Mania — box scans, screenshots, some manuals; IA `ataridiskimages` — box fronts/backs, manual scans, hashes per file; Atari Legend — magazine and review scans; MobyGames blocks curl; `data/harvest/ia-item.jsonl` has archive.org `stream-ipf` Rick Dangerous dumps, no box/manual) |
| the media row schema | `media/manifest/README.md`: `key sha256 size origin_url credit geometry kind dpi` (`kind`: crop · box-front · box-back · manual-page · leaflet · disk-label · disk-scan · screenshot · ad) — use the same field vocabulary in `SOURCES.md` rows; the guide's pictures live in git under the recorded exception, **not** under `media/<sha>/` |
| the owner's ruling | map #549 Notes: embed with attribution, URLs printed as text, images cropped to the region that matters, palette-faithful where taken from the game's screens; the exception recorded in `revivals/README.md` |

**The asks**

1. **Fetch, with provenance.** Find and fetch the outside-world pictures: box front and back, the
   printed manual's cover and the controls page, the disk label, and a period screenshot/review
   where it shows something the game's own screen data does not (a review page's own artwork). A
   real browser may open pages the plain fetcher is refused by; read each host's robots/TOS first,
   never bypass a paywall, and **record only what was actually fetched** (URL, fetch date, site,
   author/credit, sha256, bytes, dimensions) — no picture without a source, no source invented from
   memory. Crop to the region that matters with the crop rectangle recorded; keep each file at
   reasonable size (JPEG/PNG as found), no third-party watermark added or removed.
2. **The records.** `guide/img/external/SOURCES.md` — one row per picture with the media-row
   vocabulary (`kind`, `sha256`, `size`, `origin_url`, `credit`, `geometry`, fetched date, what it
   shows); the credits appendix as a new chapter (`16-credits.md`, `guide.json` entry, id
   `credits`, kicker `Appendix`) listing every external picture: what it is, where it came from,
   when fetched, whose it is, URLs printed as plain text (never `[text](http…)`; the builder prints
   external links as text, and `guide check` refuses `http` only in `href`/`src`).
3. **The chapters and the exception.** Place the pictures in `00-manual.md`, `01-the-game.md` and
   `04-the-disk-and-the-machine.md` with a caption giving the source line; amend
   `revivals/README.md`'s "revival is the owner's own record" bullet to record the artwork
   exception (external pictures with recorded provenance, per the owner's ruling) and add the one
   narrow clause to `README.md:37`'s non-negotiable 1 so the two documents agree.
4. **The witness.** Every external file has a row in `SOURCES.md` and in the appendix (count quoted);
   each `origin_url` opened at fetch time, date and sha256 in the row; `guide build` `clean: true`,
   `guide check` `clean: true` with **0** `external-url` (URLs in text only), 0 banned tokens; the
   credits chapter appears in the built sidebar; the page bytes and `files`/`lines` counts quoted;
   `revivals/README.md` and `README.md` diffs quoted. Only the-st-software moves: the-st source
   hash unchanged.

## 3. The bar to reproduce, and the landing

- **Every ticket**: the §0 readings re-taken at the start on the merged tip; the rebuilt page from
  `guide build` with its own sha and bytes quoted; `guide check` `clean: true`; the guide's markdown
  and page committed in a `the-st-software` worktree (`HEAD:main`, rebase on rejection, never the
  shared clone); `banned-tokens.txt` clean.
- **#562 and #570** move no compiled source: prove it with the content-address hash
  `git ls-tree -r <base> HEAD -- src tools tests '*.sln' | sha256sum` equal (the tree-ish before
  `--`), or quote the four `check-*` counts re-taken on the branch if a re-take is cheaper.
- **#566 and #568** move `Analysis/Guide` (and `Analysis/Assets` for the GIF writer):
  - `check-guide` and `check-guide-figures` counted **from their own run after the last edit to the
    check file** (52 / 31 today, plus the rows added — quote the printed counts, never a delta
    reasoned from the rows you think you added);
  - `check-assets` counted the same way (113 today; #568 adds rows);
  - `src/TheST.Machine` unmoved (`git diff --stat <base> HEAD -- src/TheST.Machine` empty) — these
    are analysis-layer changes;
  - the real guide check `scripts/guide-check.sh <guide-dir>` clean on the branch.
- **Order and collisions.** Take them **#562 → #566 → #568 → #570** (the price sort). #562 and #570
  touch only the-st-software; #566 and #568 both edit `Analysis/Guide/*.cs` and `GuideTemplate.cs`
  — **never two sessions in parallel** on those; #570 shares `guide.json`/`README.md` with #562 and
  #566, so it goes after them. Each ticket lands as its own commit(s) and PR; a ticket's record
  says which tree was graded.

## 4. Traps

1. **Two repos, two worktrees.** `/opt/data/the-st` and `/opt/data/the-st-software` are shared
   clones that siblings type in; the software clone also runs an hourly `SNAPSHOT` commit with
   `git add -A`. Edit and commit only in worktrees; stage explicit paths; commit messages through
   `-F`; push `HEAD:main` and rebase on rejection.
2. **`roms/` is tracked.** A previous brief's `cp -a /opt/data/the-st/roms/. roms/` overwrites the
   tracked tree — do not; only `scripts/fetch-m68000-microcode.sh` is fetched, not tracked.
3. **The HTML page is a build product.** Never edit `rick-dangerous-guide.html`; rebuild it with
   `analysis-cli guide build <guide-dir>` and commit both. Before your change the build reproduces
   the committed page byte for byte (`608d0666…`) — a different baseline sha means the clone moved:
   re-fetch and re-read before editing.
4. **`{audio}` counts players, not clips.** With a player at every mention the badge shows the
   player count; set the literal `29` or reword the badge — and say which in the record.
5. **`::name{…}` only resolves `src`/`href`; a `.json` cannot ride a data URI**
   (`application/octet-stream` needs a gzip/SNDH magic, `GuideCheck.cs:396–407`). A map viewer that
   needs the layout JSON must have the builder read it (a directive case) or inject it as a
   `data-…` attribute / `<script type="application/json">`, not as a `src=` data URI.
6. **An inline `<svg>` with `<image>` fails `svg-external`.** The stitched `level_N.svg` carries
   `<image href="data:image/png;base64,…">`; embed the SVG as `<img src="data:image/svg+xml;…">`
   (or draw the labels from the JSON over the PNG) — never paste the SVG's text into the page.
7. **No headless browser.** `guide check` decodes data URIs structurally by signature; there is no
   `decodeAudioData`, no browser network log (`playwright` absent, no chromium). Quote the check's
   own `decode` sentence and take the one manual open as the human witness — do not claim a headless
   run.
8. **Banned tokens are matched on visible text, SVG `<text>` included** (22 rules: `the project`,
   `ticket`, `owner`, `campaign`, `the analysis`, `scratch`, `\bS[1-7]\b`, …). Every caption, map
   label and credits line is prose.
9. **The catalogue and the chapter disagree on one count.** Song 0: `frames: 815` in `catalogue.json`,
   "814 frames" at `13-sound.md:157`. Reconcile it from `sound_tick`'s own counting (what one
   `frames` tick is — the last tick after the streams end?) and write the one reading in both
   places. The title's 2 963 / 59.26–59.3 is consistent.
10. **The three old recordings.** `title-tune.mp3`, `level-1-tune.mp3`, `sound-effects.mp3` are
    the measurement's evidence; after the rewrite they are unreferenced (the builder ignores unused
    files). Keep them on disk or delete them — record which, and do not leave a sentence pointing
    at them as "the clips below".
11. **Sound ids 20–26 and 28 are object touches.** The catalogue names them by effect record
    (`bookedBy`); the object family is `object_type_defs`' `type_word & 0x7F` (75 types). Do not
    guess a name from the id order.
12. **GIF is 4-bit indexed, 50 Hz clock.** Delay in **centiseconds** (1 VBL = 20 ms = 2 cs; a frame
    held 2 VBLs = 4 cs), LZW with the 4-bit minimum code size, the NETSCAPE2.0 application block
    for looping, transparent index 0 (the mask rule: planes all zero is transparent), and no
    timestamp or comment blocks — two runs must be byte-identical. A 32×21 GIF is tiny on the
    page; match the book's 4× precedent or say why not.
13. **Each animation's cadence is its handler's.** `patrol_update`'s 2-VBL hold is measured; the
    player's and `level_script_step`'s lists step on their own schedules — read each handler before
    fixing a delay, and quote the comparison of the GIF's frames against the list.
14. **External pictures are fetched, not recalled.** Every row carries an `origin_url`, a fetch
    date, a credit and the sha256 of the bytes actually saved; a host that refuses (MobyGames
    blocks curl) is skipped or opened with a browser, never worked around; nothing is embedded
    without its source line. The exception is written in both `revivals/README.md` and the repo
    `README.md` — one document contradicting the other is the defect the ticket names.

## 5. Reading list

- Map **#549** and its Notes; the four tickets (**#562**, **#566**, **#568**, **#570**) and their
  comments (the attach points the owner posted on #566 and #568, 2026-12-27T21:11).
- `Analysis/Guide/README.md` — the builder, the directives, `guide maps`, `guide check`'s nine
  rules, the figure kit. `Analysis/Guide/{GuideMarkdown,GuideBuilder,GuideCheck,GuideTemplate,LevelMaps}.cs`.
- `guide/guide.json`, `guide/banned-tokens.txt`, `guide/13-sound.md`, `guide/audio/catalogue.json`,
  `revivals/rick-dangerous/tools/levels.json`, `guide/maps/level_*.json`.
- `docs/research/st-software-sources.md` (source hosts), `media/manifest/README.md` (media rows),
  `revivals/README.md` and the repo `README.md` (the rights sentences).
- `project/body/decl/declarations.c` (`struct ObjectTypeDef`, `SoundChannel`, `SoundEffect`),
  `project/body/src/statements.c` (`patrol_update` 0x3F0E0, `patrol_handler_*` 0x3EF88…).
- `docs/handoffs/the-st-561-after-sound-render.md`, `…-564-after-stitched-maps.md`,
  `…-565-after-guide-builder.md`, `…-571-after-figure-kit.md` — the landed readings these four build on.
