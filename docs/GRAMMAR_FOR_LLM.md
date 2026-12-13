# Hanamichi for an AI agent

Hanamichi writes camera shots as text: which dancers a shot looks at, how big, from where, and how the camera
moves. The compiler places every camera from the dancers' joints. You write film words; you do not write
coordinates (you may, with `at`).

Read this file, write a `.hana`, then run `hanamichi check` and `hanamichi sheet` and look at the PNG.
Everything below is the whole language (M3: a scene in a room, with things and a cast, is below the camera;
M5: a stage and its lights, after it; M4: words for how things look, and guides for a video model, after that).

## A file

```
title "Dance, the camera moving"
dance "dance.shosa"                                     // the Shosa file: dancers, movement, song

shot 1 wide         bars 1-2   look alice bob carol  dolly in
shot 2 medium       bars 3-4   look alice  orbit left 90
shot 3 medium       bars 5     look alice  over bob
shot 4 close  low   bars 6     look alice.face  follow
shot 5 wide         bars 7     look carol  pan
shot 6              bars 8     at 3 1.5 4  lens 50  look bob
```

- One statement a line. `//` comments to the end of the line.
- `title "…"` (one), `dance "file.shosa"` (one, a path relative to the .hana file), then `shot N …` lines,
  and `line …` lines among them (below). Instead of `dance` (or as well), people can be cast one by one into a
  room (`cast`, "A scene" below).
- Number the shots 1, 2, 3 … in the order they play.
- A dancer dressed in a character in the Shosa file (`dancer alice humanoid "girl.vrm" height 150cm`) is framed
  at the character's size, as the preview draws it: its hips, head and path are read from the VRM file. Nothing
  to write for it here; a VRM that cannot be found is framed as Shosa's 1.75 m figure.
- How the MP4 ends after the last shot: `ending hold 1s fade 2s` (the default, nothing to write) keeps the last
  picture a second while the song's last notes ring, then goes to black in two, the sound with it. `ending fade 3s`
  goes to black at once; `ending none` stops with the last shot (a clip to cut into something else). One a file.

## A shot

`shot N` and then clauses in any order, each at most once:

| clause | words | default |
|---|---|---|
| size | `wide` (whole body and room), `medium` (waist up), `close` (chest up; of a part, the part fills the picture), `insert` (a thing, or a part of someone, filling 70% of the picture; not a whole person) | required, unless `at` |
| angle | `eye` (level), `low` (looks up 20°), `high` (looks down 30°) | `eye` |
| time | `bars 1-4`, `bars 5`, `beats 1-16`, `2s-4.5s`, `2s` (a length, from the end of the shot before) | required |
| look | `look alice`, `look alice bob`, `look alice.face`, `look letter` (a thing of the set, whole) | required |
| side | `from front`, `back`, `left`, `right`, `front-left`, `front-right`, `back-left`, `back-right` — the **subject's** own sides | `front` |
| movement | one of the movements below | none (a fixed camera) |
| over a shoulder | `over bob`, `over bob.left` (right when not said) | none |
| placed by hand | `at X Y Z` (metres) | none |
| lens | `lens 50` or `lens 50mm` (35 mm full frame) | the size's: wide 35, medium 50, close 85 |
| cross | `cross`: this cut crosses the line of action on purpose (below) | none |

Parts a shot can look at: `face`, `head`, `chest`, `hips`, `hands`, `leftHand`, `rightHand`, `feet`.

Bars and beats count from 1 and come from the song of the dance; a scene with no `dance` has no song and
counts in seconds only (`bars` there is HM1028). Shots should follow one another without gaps or overlaps
(warnings otherwise).

## A fixed camera

Without a movement the camera stands still for the whole shot, as close as the lens allows with everything
the size frames inside the picture **at every frame** of the shot. So a close shot of someone who moves about
stands far back and the subject is small: HM2003 warns, and the cure is `follow` or `pan`.

## Movements (one a shot)

Left and right in movements are the **camera's** own (unlike `from`). Every movement lasts the whole shot,
starting and stopping gently. Amounts are optional: without one, the composition says where it ends.

| movement | what it does | without an amount |
|---|---|---|
| `dolly in`, `dolly out` | rolls toward or away along its heading; height and lens stay | ends at the next size (wide → medium → close); `dolly in to close` names it; `dolly in 0.5m` |
| `truck left`, `truck right` | slides sideways, looking the same way | a third of the picture's width; `truck left 1m` |
| `track left`, `track right` | goes past sideways on a straight line, turning to keep the subject in the picture (the fixed camera in the middle of the line; the lens stays, so the subject is a little smaller at the ends): a bold move for a music video | as far as the camera stands from the subject (1.5 m at least); `track right 3m` |
| `zoom in`, `zoom out` | stands where the size puts it and changes the lens (in equal ratios), turning to where the size it ends at frames the subject: `wide … look zundamon zoom in to close` goes from far to her face. On two people a zoom changes little | ends at the next size; `zoom in to close` names it |
| `crane up`, `crane down` | rises or sinks, still looking at the subject | ends at the next angle (low → eye → high); `crane up to high`; `crane up 1m` |
| `pan`, `tilt` | stands still and turns after the subject (pan left–right, tilt up–down) | follows the subject; `pan left 30`, `tilt up 15` turn that many degrees regardless |
| `pan to metan` | from what `look` names to someone else: from far off on a long lens (85 mm or more), holds on the first on a third of the picture, turns (from 30% to 70% of the shot) and holds on the second on the other third. The picture is the size's or wider: just wide enough that the other stays in it at the far edge, so nobody leaves while it turns. Put the turn where a line passes from one singer to the other | — |
| `orbit left`, `orbit right` | goes round the subject at the same distance | 90°; `orbit right 45` |
| `follow` | moves with the subject, keeping distance, side and height; the size frames it at each moment | — |

Metres are written `0.5m`; degrees are bare numbers.

## Over a shoulder

`shot 3 medium bars 5 look alice over bob`: a fixed camera behind bob, on the line from bob to alice, at bob's
head height. Bob's head and shoulder come in at the near edge; alice sits a little off the middle, away from
bob. The lens is chosen so that the size frames alice. No movement, no `from`.

## Placed by hand

`at X Y Z` puts the camera there (metres; `at -2 1.5 4` is fine). World: **y up, the audience toward +z**; a
dancer facing the audience faces +z and their own left is +x. The camera looks at the middle of what `look`
names, averaged over the shot (for a whole dancer, about chest height). It may `pan` or `tilt`; nothing else
moves it. No size is needed; `from` and the angle are not used. `hanamichi check` prints where every camera
stands and the point it aims at — use it when you place one by hand.

## The line of action (the 180-degree rule)

Between two dancers runs a line. Cut from one side of it to the other and the two seem to swap places
in the picture: the compiler warns (HM3001), and the plan shows that shot red.

- **Inferred**: a shot that looks at exactly two dancers (`look alice bob`), or over one's shoulder at the
  other (`look alice over bob`), draws the line between them, until another such pair draws another.
- **Written**: `line alice bob` on a line of its own, before the shots it is for. Once you write `line`,
  the written line holds until the next `line`; `line none` means no line (and no checking) from there.
- Every shot that looks at one of the two (or over one's shoulder) is checked against the side of the last
  such shot. Shots of anyone else leave the side alone.
- Not a crossing: a shot whose camera stands **on** the line (the next may take either side), and a camera
  that **moves** across it during a shot (`orbit`): the audience sees it go round, and the side it ends on
  counts from then.
- `cross` on a shot says the cut crosses on purpose: no warning, the plan shows it orange, and its side
  counts from then. `cross` on a shot that crosses nothing is HM3008.
- The line also picks defaults: `over bob` without a shoulder takes the shoulder on the line's side, and a
  group turned apart from the front or the back (HM2004) turns toward the line's side.

`hanamichi check` prints, under each camera, the line and which side it saw (`alice on the left of bob`).

## A scene: a room, things, a cast, lines (M3)

```
title "The letter"
room 6x5 height 2.4                       // the floor's middle is 0 0; +z is the south wall (the audience's side)
window north at 0 width 1.6               // the backdrop shows through it
door east at -1
table at 0 -1.9
chair at -0.9 -1.9 facing table
prop lamp "lamp.glb" on table
backdrop "dusk.png"

cast hanako "talk.shosa" dancer hanako  at -0.5 -0.3  facing taro
cast taro   "talk.shosa" dancer taro    at 0.5 -0.3   facing hanako
prop letter "letter.glb" held hanako.rightHand
put letter held taro.rightHand at 6.5s

shot 1 wide     0s-3s  look hanako taro
shot 2 medium   2.5s   over taro  look hanako
say hanako "I could never give it to you." 3.2s-5.4s
shot 3 medium   2s     over hanako  look taro
shot 4 insert   1.5s   look letter  from left  follow
shot 5 wide     3s     look hanako taro
```

One file is one scene. Every statement here is optional; the order is free (a `put` or a `say` usually sits
among the shots it belongs with). Directions as everywhere: y up, +z toward the audience (south), +x is
stage left (east). `facing` counts from the front (+z).

| statement | words | default |
|---|---|---|
| room | `room 6x5 height 2.4`: width (x) by depth (z), centred on 0 0 | no room: a bare floor |
| a wall away | `open south` (several: `open south west`): no wall there, a stage set | four walls and a ceiling |
| window | `window north at 0 width 1.6 height 1.2 sill 0.9`; `at` is along the wall from its middle (x on north and south, z on east and west) | width 1.2, height 1.2, sill 0.9 |
| door | `door east at -1 width 0.9 height 2` | width 0.9, height 2 |
| set piece | `table`, `chair`, `sofa`, `shelf`, `bed`, then a name if there are two (`chair c2`), `at X Z`, `facing …`, `size WxD`, `height H` | at 0 0, facing front, its own size |
| box | `box crate at 2 1 size 0.5x0.5 height 0.5`: a named grey box | 0.5 m |
| prop | `prop NAME ["x.glb"]` and where: `at X Z [up Y]`, `on table` (on its top), `held hanako.rightHand` (goes with the hand); `height H` scales the model; without a file `size WxD height H` makes a grey box; `facing front`/`left 30` turns it | required: where; a 0.2 m box |
| put | `put letter held taro.rightHand at 6.5s` (or `at X Z`, `on table`): from that second the prop is there | — |
| backdrop | `backdrop "dusk.png" turn 90`: a 360° picture (equirectangular) far round the set, seen through windows and open walls in the preview and the MP4. The picture's middle is north (−z, the far wall); `turn 90` takes it east, clockwise from above | none |
| cast | `cast NAME "x.shosa" [dancer D] [at X Z] [facing …] [starts 2s] [loop]`: one dancer of a Shosa file, moved so they begin at `at` facing that way. Or `on chair` / `on sofa left` (instead of `at` and `facing`): someone who sits down in their file (`height { sit(0.45m) }`) is moved so that, seated, they are on that set piece, facing the way it faces | the dancer's own place and facing; `dancer` is needed when the file has several |
| say | `say hanako "…" 3s-5s`, `say hanako "…" 2s` (from the end of the line before), `say hanako "…" shot 2` (while shot 2 plays) | — |

Sizes of the set pieces (width x depth, height; seat or top): table 1.2x0.7, 0.72; chair 0.45x0.45, 0.9
(seat 0.45, the back behind the seat); sofa 1.8x0.85, 0.85 (seat 0.42); shelf 0.8x0.35, 1.8; bed 1.0x2.0, 0.5.
`facing` of a set piece is the way its front (a chair's seat) faces: `facing table` turns it toward the table.

- `facing` takes a name (someone of the cast, or a set piece), or `front`, `back`, `stageLeft`, `stageRight`,
  or `left 30` / `right 30` (degrees from the front toward that side).
- The cast's names are their names in the scene (`look hanako`); `dancer` names the one in the Shosa file.
  A cast moves as Shosa solved it — Hanamichi does not change a movement. Before `starts` they stand in their
  first pose; after their movement ends they stand in the last (HM1027 says so) unless `loop`.
- **Sitting**: in the Shosa file the dancer sits with `height { sit(0.45m) }` (the seat's height in the brackets:
  the chair's 0.45, the sofa's 0.42 — HM1044 warns when it is not the piece's); in the scene `cast … on chair`
  puts them there. Hanamichi finds the moment they are down and moves and turns the whole path so that then their hips
  are over the seat — in its middle, at most 0.25 m behind its front (on a deep sofa the shins then clear the
  edge) — and they face the way the piece faces. `left` and `right` (the sitter's) take one end of a wide seat,
  0.4 m from the middle (less on a seat under 1.6 m wide). Wherever they stand or walk before sitting goes with it: write the walk to the seat in
  Shosa and `on` puts its end on the chair. Turn the piece (`chair at … facing sofa`), not the person.
  `hanamichi check` says "(so that they sit on the chair)" after where they begin. Sample: `samples/sit.hana`.
- A prop held in a hand (`rightHand`, `leftHand`) is pinched by its edge between the thumb and the first finger,
  about 12 cm out from the wrist, and lies along the forearm beyond the hand (below it when the arm hangs). Held at
  any other joint, its middle is at the joint. Write that hand `pinch` in the Shosa file too, for the preview's hands.
- Handing a prop over (`put … held` at a second): in the Shosa file, both arms leave the meeting place at that second
  (`b.hand:1/2 then:1 down` on the giver). A giver's empty hand that stays at the other's hand follows it, and a video
  generator draws it gripping the other's wrist or arm.
- The camera is solved inside the walls: where it would stand outside (or within 0.15 m of a wall) or inside a
  set piece, it comes nearer along its line and its lens gets shorter to keep the picture, down to 18 mm
  (HM2005 says so). In a small room, a `wide` shot of two people needs about 2.5 m in front of them; or
  `open south`. A camera placed by hand (`at`) stays where it is put.
- `hanamichi check` prints the set, the props (where, and from when), the cast (where and which way they begin,
  and when they move) and, under each shot, the lines said in it.
- In the sheet the set is grey (no backdrop; a window is a pale pane) and each line said gets a row under the
  shot's pictures (Japanese words are not drawn there: the row gives their count; `check` has the words).
  The preview and the MP4 show the set, the props' models, the backdrop, and the lines as subtitles.

## A stage and its lights (M5)

A song and its dance on a stage, lit in the words of real stage lighting: the preview and the MP4 show the light,
the haze's beams and a bloom, as a music video. Sample: `samples/stage/stage.hana` (the whole song).

```
dance "song.shosa"
stage 8x5 up 0.6                       // the stage's floor is where the dancers stand (y 0); the audience's is 0.6 m below
floor gloss black pattern stars        // LED stars in the floor, glowing with the screen's cues
screen back "screen.png"               // the back wall is an LED screen: a picture (white light, coloured by the cues) or a colour
haze 30%                               // the beams show in it
starcloth                              // the back wall round the screen twinkles
riser at 0 -2.1 size 5x0.8 height 0.3
stairs at 0 2.5                        // down from the front edge to the audience's floor

truss front at 0 3.5 up 6              // a bar across the stage (along x): under its middle at x z, up metres above the stage's floor
truss back  at 0 -2.2 up 5.5
fixture wash x4 wash       on front    // a group: its name, how many, the kind, the truss (spread evenly from stage right)
fixture beam x6 moving     on back
fixture pin     followspot at 0 12 up 4

cue 1 Intro    wash 70% blue fade 2s; beam 60% uv tilt 25 sweep 2bars delay 1/4; pin 40% on zundamon metan full
cue 2 Verse1   wash 50% warm; beam 40% cyan on zundamon metan; pin on zundamon
cue 3 bars 7   pin on metan
cue 4 Chorus   wash 70% white; beam magenta tilt 35 sweep 1bar delay 1/8; pin off; screen magenta pulse beat; floor hearts
cue 5 bars 33  blackout fade 0.5s
```

| statement | words | default |
|---|---|---|
| stage | `stage 8x5 [up 0.6] [height 6]`: width (x) by depth (z) about 0 0; `up` how high its floor is above the audience's; `height` its back wall (at the far edge, −z). The sides and the front are open; round it is dark. Not with `room` | up 0.6, height 6 |
| floor | `floor gloss black [pattern stars]`, `floor matte #303040`: the finish (`gloss`, `matte`), a colour (`black`, `grey`, a light's colour below) and an LED pattern in it, small things all over and one big figure in the middle, flashing on every beat and more on each bar's first: `stars` (twinkling stars and glitter; a big star turning), `rings` (rings going out from the middle; spokes lit in turn), `tiles` (LED tiles; a diamond going out on every beat, a checker turning over on every bar), `hearts` (small hearts; a big heart beating, another going out on every bar). A cue changes it: `floor hearts` (the new one wipes out from the middle in a beat), so each section can have its own. The pattern, the strip along the deck's front that comes with it, and the starcloth are on the screen's channel: its colour, level and `pulse`, dark in a blackout (without a screen, a steady white) | `gloss grey`, no pattern |
| screen | `screen back "screen.png"` or `screen back blue`: the back wall as an LED screen, 16:9, as wide as fits. A picture (.png, .jpg) is best white light on black: the screen shows it times its colour | none |
| haze | `haze 30%`: how much the beams show | 0% |
| starcloth | `starcloth [colour]`: the back wall round the screen as a black drape of twinkling LEDs (white unless a colour is given, a little of the screen's colour in it); a figure runs out from the screen's middle on its LEDs with the song, by the floor's pattern (rays, rings, bands going up); it fades out past the stage's sides | none |
| riser, stairs | set pieces (see "A scene"): `riser [name] at X Z size WxD height H` (black); `stairs at X Z [facing …] [size WxD]`: `at` the middle of the top edge, going down the way it faces | riser 2x1, 0.4; stairs 1.2 wide |
| truss | `truss NAME at X Z up Y [width W]` | width: the stage's + 1 m |
| fixture | `fixture NAME [xN] KIND on TRUSS` (N of them, spread evenly along it from stage right, −x) or `fixture NAME KIND at X Z up Y` (one) | 1 |
| cue | `cue N TIME CHANGE; CHANGE; …`: from that moment, the changes | — |

Kinds of fixture: `wash` (wide, soft, 40°), `spot` (a hard-edged 20° circle), `moving` (a moving head: a narrow
10° beam with pan and tilt; it follows and sweeps), `strobe` (70°), `followspot` (an operator's spot that follows
someone, 8°), `led` (a soft 60° bar). One of a group is `beam.3` (the third from stage right).

**Time of a cue**: a moment, `bars 9`, `beats 33`, `12.5s`, or a section of the song as the Shosa file names it
(`Chorus`, every time it comes; `Chorus.2`, the second). A cue holds until a later cue changes the same values, as a
lighting desk tracks: a change sets only what it says. Before the first cue the stage is dark (with no cue at all,
it is plainly lit). A **shot** may be timed by a section too: `shot 4 wide Chorus.2 look …` (a section that comes
more than once needs its number; write the section before `look`).

**A change**: a group (`wash`), one of it (`beam.3`), `all` (every fixture), `screen`, or `blackout` (every light and
the screen out; only `fade` with it), then any of the words below. `floor` takes only a pattern (`floor hearts`): its
colour, level and pulse are the screen's.

| words | what |
|---|---|
| `80%`, `off`, `on` | the level. Naming a group that is off, with no level, lights it at 100% |
| `white`, `warm`, `cool`, `red`, `orange`, `amber`, `yellow`, `lime`, `green`, `cyan`, `blue`, `uv`, `purple`, `magenta`, `pink`, `#rrggbb` | the colour |
| `on zundamon`, `on zundamon metan`, `on zundamon.face`, then `upper`, `full` or `face` | aim at people. `moving` and `followspot` follow them every frame and fit the beam to them (a followspot takes the upper body when not told, a moving head at most 18°); the others are focused once, where the people are as the cue begins |
| `at X Z` | aim at a place on the floor |
| `pan 30`, `tilt 45` | degrees: tilt from straight down, pan round from the audience (+z) toward stage left (+x); a hanging fixture tilts at most 135° (HM4003) |
| `zoom 15` | the beam's width in degrees (2–120) |
| `sweep 1bar`, `chase 1/8`, `pulse beat`, `strobe 1/2` | an effect on the song's beat: `sweep` swings the pan 30° each way (moving heads and followspots only), `chase` lights the group's fixtures one after another, `pulse` flashes on the beat and dies away, `strobe` flashes. How often: `beat`, `bar`, `2bars`, `1/4` (a quarter note, a beat), `1/8`, `1/16` |
| `still` | stop the effect |
| `delay 1/8` | each fixture of the group runs its effect this much after the one before (a sweep becomes a wave) |
| `fade 2s` | how long the change takes (from what it looked like then); without it the change is at once, on the beat |

The screen takes a level, a colour, `pulse`, `strobe`, `still` and `fade`.

- Placed by hand, a camera stays where it is put; a solved one on a stage may stand in front of it, down to just
  above the audience's floor (a low angle from the house).
- `hanamichi check` prints the stage, the trusses and fixtures, every cue with the seconds it begins, and under each shot
  the cue it plays in and the light on whom it looks at in its middle (a sum of the beams on them: a white wash at
  full gives 0.5; below 0.2 is dark).
- The sheet stays grey (a storyboard); the plan shows the stage and the trusses. `hanamichi cues FILE.hana` writes every
  fixture's level, colour, pan, tilt and zoom at every frame as JSON (to drive real lights later).

## How things look, and guides for a video model (M4)

Hanamichi does not paint the final picture: it hands a video model what keeps the picture right — the camera, the
layout and the poses as guide videos, and the words. Add the words to the scene:

```
style "a quiet Japanese film, 35mm, soft warm dusk light"        // goes into every shot's prompt
describe room "a small old Tokyo apartment, wooden floor"
describe hanako "a young woman with short black hair in a navy cardigan" picture "hanako.png"
describe taro "a young man with glasses in a white shirt"
describe letter "a cream envelope with a red wax seal"
describe shot 2 "she hesitates before speaking"                   // this shot only
```

| statement | words |
|---|---|
| style | `style "…"`: how the whole scene looks (film, lens, light). One a file |
| describe | `describe NAME "…" [picture "x.png"]`: how someone of the cast, a set piece or a prop looks; `picture` is a reference image for the model. `describe room "…"`: the room. `describe shot N "…"`: words for that shot only (no picture) |

Write descriptions in English, the way a prompt says them: a noun phrase ("a young woman in a navy
cardigan"), not a sentence. The same words go into every shot the person is in: that is what keeps them the
same person from cut to cut. Then:

```
hanamichi guides FILE.hana [-o DIR] [--size 832x480] [--fps 16] [--shot 2]
```

writes, for each shot, `DIR/shotNN/` (DIR is FILE.guides when not given):

- `depth/`, `pose/`, `lines/`, `mask/`: numbered PNGs, one a frame at `--fps`, and an MP4 of each when ffmpeg
  is on the PATH. depth: white near (one scale for the whole shot). pose: OpenPose's 18 points and colours
  (no face from behind; a point a wall or a table hides is left out). lines: where faces meet. mask: a colour
  for each person and prop (the table is in `prompt.json`). People are drawn as rounded volumes round their
  bones; the set and props as boxes.
- `first.png`: the first frame as the sheet draws it.
- `prompt.json`: `prompt` (the camera in film words, who and what is in the picture by their `describe`, who
  is speaking (not the words: a model would write them on the picture), the shot's words, the room, the style),
  `camera`, `pictures` (the reference images of the people in the picture), `says`, `frames`, the files.

and `DIR/guides.json` (every shot) and `DIR/FILE.otio` (the edit as OpenTimelineIO: a clip for each shot, the
lines as markers). `hanamichi otio FILE.hana --media DIR` writes the edit with the generated videos
`DIR/shotNN.mp4` as the clips' media.

To make the real picture on this PC (a tool beside Hanamichi, not Hanamichi itself; ComfyUI with Wan2.2 Fun 5B Control):

```
tools\generate.ps1 FILE.hana [-Shots 1,2] [-Control auto|depth|pose|lines|mask] [-Seed 1] [-Steps 20] [-Prompt "…"]
```

writes `out\gen\FILE\shotNN.mp4` and `compare.mp4` (the grey V-conte beside the generated shot). Learned from
`talk.hana` (DESIGN.md 7.5):

- `auto` (the default) gives wide and insert shots the depth guide (it holds the room, the set pieces and
  the props) and medium and close-up shots the pose guide (depth's rounded bodies come out as illustration
  with puffed shoulders whatever the style says; pose leaves the people real, but the set is the model's own).
- Make the people differ in what a camera sees from behind too (hair, the colour of the clothes): an
  over-the-shoulder shot sees one of them only from behind, and the model gives a look to whoever it can.

## Notes the solver gives (not errors)

- HM2001: a low angle tilts less, or the camera would go under the floor, or (in front of a stage, a shot that frames the feet) under the stage's floor, where its front edge would hide the feet: such a camera comes up to the stage's floor.
- HM2002: the subject faces every way during the shot; its front is taken as the audience's side.
- HM2003 (warning): a fixed camera leaves the subject small (under half the picture); use `follow` or `pan`.
- HM2004: several dancers stand one behind another from the side asked for; the side is turned toward the
  front (up to 45°) to keep them apart. `from left` of three dancers in a row becomes a three-quarter view.
- HM2005: the camera came in from outside the walls or out of a set piece, with a shorter lens (M3).
- HM1027: someone of the cast stands still after their movement ends (`loop` to go round).
- HM1043: a shot films someone with no `describe` (only once the file has a `style` or a `describe`): the
  prompt calls them "a person".

## The lights (warnings, M5)

- HM4001: someone a shot looks at is in the dark for more than half of it (below 0.2: `check` prints the light on
  them). Light them (`pin on zundamon`), or film someone in the light.
- HM4002: the lights flash more than 3 times a second (a strobe, a fast pulse, or the screen): that can bring on
  seizures in people with photosensitive epilepsy, and broadcasters and the web (WCAG 2.3.1) keep under 3. Said once
  on the cue that starts it. Slow it (`strobe 1/2`) or keep it short.
- HM4003: a tilt past 135° from straight down.
- HM4004: a dancer steps off the stage (the moment, the edge and how far are given): a bigger stage, or move them in
  the Shosa file.

## Film grammar (warnings: the shot is still filmed)

- HM3001: the cut crosses the line of action (above). Keep to the side, or write `cross`.
- HM3002: a jump cut: the same subject from less than 30° away at nearly the same size. Change the size a
  step or the side by 30° or more.
- HM3003: what the shot looks at leaves the picture for 0.2 s or more (usually a move or a camera placed by
  hand). The message says when.
- HM3004: another dancer stands in front of what the shot looks at for 0.2 s or more (a dancer the same shot
  also looks at: for a third of the shot). Film from another side, or `high`.
- HM3005: the camera is inside a dancer.
- HM3006: one dancer, walking across a cut, goes right in one picture and left in the next. `cross` if meant.
- HM3007 (information): a shot written in seconds cuts between beats; the message gives the second of the
  nearest beat. `bars` and `beats` always cut on the beat.
- HM3008: `cross` on a shot that crosses nothing.
- HM3004 counts set pieces and props in the way too ("the shelf is in front of hanako").
- HM3009: a camera placed by hand stands outside the walls or inside a set piece (or a solved one finds no
  free place on its line). A moving camera that finds no place for a while (`follow` after someone who walks
  out through a wall) stops at its last place inside and turns to keep aiming; the message says for how long.
- HM3010 (information): a line is too fast to read (Japanese over 8 characters a second, English over 15).
- HM1025: someone of the cast goes into a wall or through a set piece (the moment and the joint are given):
  move them (`at`) or the piece.
- HM1026: the same person says a line before the last has ended.

## Errors you may meet

HM0xxx: the line does not parse (each message shows the right form). HM1004–1006: no size, time or look.
HM1007: no such dancer. HM1008: no such part. HM1012: a time or an amount that cannot be. HM1017: a
movement by composition with nowhere to go (`dolly in` from close: say how far). HM1018: `to` the wrong way.
HM1019: a shoulder is left or right. HM1020: over bob's shoulder, look at someone else. HM1021: `at` or
`over` with a movement it cannot have. HM1022 (warning): a clause that is not used. HM1023: a lens outside
8–1200 mm. HM1024: a `line` between a dancer and themselves. M3: HM1028 `bars` without a song; HM1029
`insert` of a whole person; HM1030 no such dancer in the Shosa file (or `dancer` missing); HM1031 a name used
twice; HM1032 another skeleton; HM1033 a place that cannot be (a cast `held`, `facing` with `on`, facing oneself); HM1034
`open`, `window` or `door` without a room; HM1035 an opening past the wall's end; HM1036 (warning) a set piece
through the walls; HM1037 a prop with no place; HM1038 `say … shot N` of a shot that is not there; HM1002 a
model or backdrop file not found (a grey box stands in). M4: HM1039 `describe` of no one; HM1040 (warning)
described twice; HM1041 `describe shot N` of a shot that is not there; HM1042 (warning) a picture on a shot;
HM1002 a `picture` not found. HM1044 a seat that cannot be: the dancer never sits (error), sits on another height than the piece's seat, or `left`/`right` on a piece that seats one (warnings).
M5: HM1045 a section the song does not have, or one that comes more than once without its number (`Chorus.2`);
HM1046 the stage (none written for a floor, screen, haze, starcloth, truss, fixture or cue; a room with it; two of a kind;
stairs without a stage); HM1047 a truss or fixture (no such truss, a name used twice, several fixtures `at` one
place); HM1048 a cue (no such group or unit, a level or zoom out of range, `sweep` on a fixture without motors,
`on` with `pan`/`tilt`, the screen given an aim, a cue number twice). HM1049 an `ending` hold or fade outside 0–30 s.

## Working

```
hanamichi check FILE.hana                       # diagnostics, then each shot: its time and where its camera stands
hanamichi sheet FILE.hana -o FILE.png           # each shot at its first, middle and last frame: look at it
hanamichi sheet A.hana --against B.hana -o x.png   # two versions, shot by shot
hanamichi plan FILE.hana -o FILE.plan.png       # the plan from above: all shots, then each shot
hanamichi cameras FILE.hana                     # the solved cameras as JSON (a pose per frame for a moving one)
hanamichi guides FILE.hana                      # guides and prompts for a video model, and the edit (.otio)
hanamichi cues FILE.hana [-o x.json]            # every fixture's level, colour, pan, tilt and zoom at every frame (M5)
```

In the sheet the dancers a shot looks at are in colour (left limbs blue, right red), the others grey. The
small square at the left of each row is the plan from above (the audience at the bottom): the dancers'
paths, the line of action dashed, the camera's fan, the camera of the shot it is compared with in grey; red
when the cut crosses the line.
Change one shot's line and only that shot changes. When the choreography changes, run again: the cameras
follow it.
