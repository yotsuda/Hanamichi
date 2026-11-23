# Bamen for an AI agent

Bamen writes camera shots as text: which dancers a shot looks at, how big, from where, and how the camera
moves. The compiler places every camera from the dancers' joints. You write film words; you do not write
coordinates (you may, with `at`).

Read this file, write a `.bamen`, then run `bamen check` and `bamen sheet` and look at the PNG.
Everything below is the whole language (M1).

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
- `title "…"` (one), `dance "file.shosa"` (one, a path relative to the .bamen file), then `shot N …` lines.
- Number the shots 1, 2, 3 … in the order they play.

## A shot

`shot N` and then clauses in any order, each at most once:

| clause | words | default |
|---|---|---|
| size | `wide` (whole body and room), `medium` (waist up), `close` (chest up; of a part, the part fills the picture) | required, unless `at` |
| angle | `eye` (level), `low` (looks up 20°), `high` (looks down 30°) | `eye` |
| time | `bars 1-4`, `bars 5`, `beats 1-16`, `2s-4.5s`, `2s` (a length, from the end of the shot before) | required |
| look | `look alice`, `look alice bob`, `look alice.face` | required |
| side | `from front`, `back`, `left`, `right`, `front-left`, `front-right`, `back-left`, `back-right` — the **subject's** own sides | `front` |
| movement | one of the movements below | none (a fixed camera) |
| over a shoulder | `over bob`, `over bob.left` (right when not said) | none |
| placed by hand | `at X Y Z` (metres) | none |
| lens | `lens 50` or `lens 50mm` (35 mm full frame) | the size's: wide 35, medium 50, close 85 |

Parts a shot can look at: `face`, `head`, `chest`, `hips`, `hands`, `leftHand`, `rightHand`, `feet`.

Bars and beats count from 1 and come from the song of the dance. Shots should follow one another without
gaps or overlaps (warnings otherwise).

## A fixed camera

Without a movement the camera stands still for the whole shot, as close as the lens allows with everything
the size frames inside the picture **at every frame** of the shot. So a close shot of someone who moves about
stands far back and the subject is small: BM2003 warns, and the cure is `follow` or `pan`.

## Movements (one a shot)

Left and right in movements are the **camera's** own (unlike `from`). Every movement lasts the whole shot,
starting and stopping gently. Amounts are optional: without one, the composition says where it ends.

| movement | what it does | without an amount |
|---|---|---|
| `dolly in`, `dolly out` | rolls toward or away along its heading; height and lens stay | ends at the next size (wide → medium → close); `dolly in to close` names it; `dolly in 0.5m` |
| `truck left`, `truck right` | slides sideways, looking the same way | a third of the picture's width; `truck left 1m` |
| `crane up`, `crane down` | rises or sinks, still looking at the subject | ends at the next angle (low → eye → high); `crane up to high`; `crane up 1m` |
| `pan`, `tilt` | stands still and turns after the subject (pan left–right, tilt up–down) | follows the subject; `pan left 30`, `tilt up 15` turn that many degrees regardless |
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
moves it. No size is needed; `from` and the angle are not used. `bamen check` prints where every camera
stands and the point it aims at — use it when you place one by hand.

## Notes the solver gives (not errors)

- BM2001: a low angle tilts less, or the camera would go under the floor.
- BM2002: the subject faces every way during the shot; its front is taken as the audience's side.
- BM2003 (warning): a fixed camera leaves the subject small (under half the picture); use `follow` or `pan`.
- BM2004: several dancers stand one behind another from the side asked for; the side is turned toward the
  front (up to 45°) to keep them apart. `from left` of three dancers in a row becomes a three-quarter view.

## Errors you may meet

BM0xxx: the line does not parse (each message shows the right form). BM1004–1006: no size, time or look.
BM1007: no such dancer. BM1008: no such part. BM1012: a time or an amount that cannot be. BM1017: a
movement by composition with nowhere to go (`dolly in` from close: say how far). BM1018: `to` the wrong way.
BM1019: a shoulder is left or right. BM1020: over bob's shoulder, look at someone else. BM1021: `at` or
`over` with a movement it cannot have. BM1022 (warning): a clause that is not used. BM1023: a lens outside
8–1200 mm.

## Working

```
bamen check FILE.bamen                       # diagnostics, then each shot: its time and where its camera stands
bamen sheet FILE.bamen -o FILE.png           # each shot at its first, middle and last frame: look at it
bamen sheet A.bamen --against B.bamen -o x.png   # two versions, shot by shot
bamen cameras FILE.bamen                     # the solved cameras as JSON (a pose per frame for a moving one)
```

In the sheet the dancers a shot looks at are in colour (left limbs blue, right red), the others grey.
Change one shot's line and only that shot changes. When the choreography changes, run again: the cameras
follow it.
