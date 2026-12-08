# Bamen 3D Storyboard

Write the shots as text, and watch a moving storyboard beside the source.

Bamen (場面, "scene") is to the camera what [Shosa](https://marketplace.visualstudio.com/items?itemName=yotsuda.shosa)
is to movement: a small language you can read, diff and mend. You say which dancers a shot looks at, how big,
from where and how the camera moves, in the words of film; Bamen places every camera from the figures' joints
and the set, and checks each cut against the grammar of film.

```
dance "dance.shosa"                  // the dancers, their movement and the song

shot 1 wide   bars 1-2  look alice bob carol  dolly in      // ends one size closer
shot 2 medium bars 3-4  look alice  orbit left 90
shot 3 medium bars 5    look alice  over bob                // over bob's shoulder
shot 4 close  bars 6    look alice.face  follow              // keeps close as she moves
shot 5 wide   bars 7    look carol  pan                     // stands still, turns after her
shot 6        bars 8    at 3 1.5 4  lens 50  look bob       // a camera placed by hand
```

## What it does

- **The preview** (the button at the top right of a `.bamen` editor, or **Bamen: Open Preview to the Side**)
  plays the dance through each shot's camera, cut by cut, with the song. The line of the shot being shown
  lights up, and a plan from above in the corner shows where the camera stands and the line of action.
- **Diagnostics as you type**: a subject out of frame or hidden behind a wall, a cut across the 180-degree
  line, a jump cut, a fixed camera that leaves its subject small, a bone that passes through the furniture.
- **Bamen: Export MP4 Video…** writes the animatic (1920×1080, with the song and the subtitles).
- **A scene in a room**: walls, windows, doors, furniture (`table`, `chair`, `sofa`, `shelf`, `bed`, `box`),
  your own `.glb` props, a backdrop, people cast one by one, sitting on a chair or a sofa, and the lines they
  `say` as subtitles.
- **Guides for a video model**: `bamen guides` writes, for each shot, depth, pose, line and mask images and a
  prompt, and the edit as OpenTimelineIO, so a video model keeps the same people, set and camera in every shot.

## In a terminal, and for AI agents

The extension puts the `bamen` compiler on the PATH of VS Code's terminals:

```
bamen grammar               the whole language in one text, for an AI that will write it
bamen check  scene.bamen    diagnostics, and what each shot came to
bamen sheet  scene.bamen    the storyboard sheet: each shot's first, middle and last frame, as PNG
bamen plan   scene.bamen    the plan from above, as PNG
bamen guides scene.bamen    guides for a video model, and the edit as .otio
```

An agent reads `bamen grammar`, writes a `.bamen`, runs `bamen check` and `bamen sheet`, and looks at the
picture.

## What it needs

- **Windows (x64).**
- **The Shosa extension**, which solves the dance: it is installed with Bamen. A `.bamen` file films the
  dance of a Shosa file (`dance "dance.shosa"`) or a cast of people in a room.
- **The Lily# extension**, for the song of a dance written to a Lily# score (optional: without it the
  preview is silent).

## Samples

The repository has a sample for each part of the language:
[dance](https://github.com/yotsuda/Bamen/blob/main/samples/dance.bamen) (fixed cameras),
[camera-moving](https://github.com/yotsuda/Bamen/blob/main/samples/camera-moving.bamen),
[line](https://github.com/yotsuda/Bamen/blob/main/samples/line.bamen) (the line of action),
[talk](https://github.com/yotsuda/Bamen/blob/main/samples/talk.bamen) (a scene in a room) and
[sit](https://github.com/yotsuda/Bamen/blob/main/samples/sit.bamen), each beside its `.shosa`.

## License

MIT. The third-party software in the package, and the font of the icon, are listed in
THIRD-PARTY-NOTICES.txt inside it.
