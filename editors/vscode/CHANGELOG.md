# Changelog

## 0.1.0 — 2026-12-09

The first release, for Windows (x64): **Hanamichi 3D Storyboard** in the Extensions view and the Marketplace; its
commands, settings and files are `hanamichi`. The Shosa extension (0.3.0 or later) is installed with it and solves
the dance; songs need the Lily# extension.

### Writing the shots

- A shot is a size (`wide`, `medium`, `close`, `insert`), an angle (`eye`, `low`, `high`), a time (bars, beats
  or seconds), what it looks at (dancers, a part of one such as `alice.face`, or a thing of the set) and the
  side it is seen from. The camera is placed from the figures' joints: as close as the lens allows with
  everything the size frames in the picture at every frame.
- The camera moves: `dolly`, `truck`, `crane`, `pan`, `tilt`, `orbit`, `follow`, `track` (past the subject, turning to
  keep it), `zoom` (from far to a face), `pan to` (from one singer to the other); over a shoulder (`over bob`);
  placed by hand (`at X Y Z`, `lens 50`).
- The line of action: inferred from the shots or written (`line alice bob`), kept from cut to cut, crossed on
  purpose with `cross`.
- A scene in a room: `room`, `window`, `door`, `open`; furniture (`table`, `chair`, `sofa`, `shelf`, `bed`,
  `box`); props from `.glb` files (`prop`, `put`); a `backdrop`; people cast one by one (`cast`), sitting with
  `cast … on chair` or `on sofa left`; what they `say`, as subtitles; `insert` shots of a thing.
- Words for how it looks, for a video model: `describe` and `style`.
- How the film ends: the last picture holds a second and fades to black in two as the song rings out
  (`ending hold 1s fade 2s`, the default; `ending none` stops with the last shot).
- A stage and its lights, for a music video: `stage` (with `riser` and `stairs`), a `floor` with an LED pattern
  (`pattern stars`, `rings`, `tiles`, `hearts`: a big figure in the middle, flashing on the beat and the bar, changed by a cue), an LED `screen` on the back wall and a `starcloth` round it, `haze`;
  `truss` and `fixture` (wash, spot, moving heads, strobe, followspot, LED bars), and `cue`s timed by the song's
  sections, aimed at the dancers, with fades, sweeps, chases, pulses and strobes on the beat. `hanamichi cues`
  gives every fixture's level, colour, pan, tilt and zoom at every frame.

### Checking

- Diagnostics as you type: a subject out of frame or hidden behind a wall or the furniture, a fixed camera that
  leaves its subject small, a camera outside the room, a bone through the furniture, and the grammar of film
  (crossing the line, jump cuts, a dancer who walks right in one picture and left in the next, a cut between
  beats, a subtitle too fast to read).

### Seeing

- The preview plays the dance through each shot's camera, cut by cut, with the song; the line of the shot
  being shown lights up; a plan from above in the corner, red on a cut across the line.
- **Hanamichi: Export MP4 Video…** (the MP4 button of the preview): the animatic at 1920×1080, with the song and the
  subtitles; the plan stays in the preview. A song Lily# sings is waited for, so that the video has its voices.

### In a terminal

- The extension puts `hanamichi` on the PATH of VS Code's terminals: `hanamichi grammar` (the language for an AI that
  will write it), `check`, `cameras` (JSON), `sheet` and `plan` (PNG), `preview` (JSON), `guides` (depth,
  pose, line and mask images and a prompt for each shot, for a video model) and `otio` (the edit as
  OpenTimelineIO).
