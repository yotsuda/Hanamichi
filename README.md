# Hanamichi

Write the shots as text, and watch a moving storyboard beside the source.
Hanamichi (花道, the walkway through the audience to a kabuki stage) is to the camera what [Shosa](https://github.com/yotsuda/Shosa) is to movement and
[Lily#](https://yotsuda.github.io/LilySharp/) is to music: a small language you can read, diff and mend, which
compiles to an animatic, a storyboard sheet and files other tools load.

```
dance "dance.shosa"                  // the dancers, their movement and the song

shot 1 wide   eye  bars 1-4  look alice bob carol
shot 2 medium low  bars 5-6  look alice
shot 3 close       bars 7-8  look alice.face
```

The camera moves in the same words (`samples/camera-moving.hana`):

```
shot 1 wide   bars 1-2  look alice bob carol  dolly in      // ends one size closer
shot 2 medium bars 3-4  look alice  orbit left 90
shot 3 medium bars 5    look alice  over bob                // over bob's shoulder
shot 4 close  bars 6    look alice.face  follow              // keeps close as she moves
shot 5 wide   bars 7    look carol  pan                     // stands still, turns after her
shot 6        bars 8    at 3 1.5 4  lens 50  look bob       // a camera placed by hand
```

The camera is written in the words of film, not in coordinates: the compiler places it from the figures'
joints and the set, and checks the cut against the grammar of film (the 180-degree line, jump cuts, a subject
out of frame or hidden behind a wall).

## What it is for

- **The control layer AI video lacks.** The same figures and the same set in every shot, a camera you can
  name, and one shot changed while the rest stay. The frames can go to a video model as guides.
- **Music videos and dance videos** from Lily# songs and Shosa choreography.
- **Cutscenes** for small game teams, exported with the camera.
- **Agents.** The whole language is one text an agent reads ([docs/GRAMMAR_FOR_LLM.md](docs/GRAMMAR_FOR_LLM.md));
  the compiler checks what it wrote and draws it.

It does not render the final picture, model in 3D, or make movement (Shosa and other sources do).

## Status

0.1.0 is the first release: **Hanamichi 3D Storyboard** for VS Code on Windows (x64), from the Marketplace
(`yotsuda.hanamichi`; the Shosa extension comes with it). It has fixed and moving cameras (dolly, truck, crane,
pan, tilt, orbit, follow, over the shoulder, placed by hand), the line of action and the grammar of film,
scenes in a room with furniture, props, a cast and subtitles, and guides for a video model (`hanamichi guides`,
OpenTimelineIO). The preview plays the dance cut by cut and writes an MP4 with the song; the extension puts
the `hanamichi` compiler on the PATH of VS Code's terminals (`hanamichi grammar` gives the language to an agent).
What changed is in [editors/vscode/CHANGELOG.md](editors/vscode/CHANGELOG.md). The design and the plan are
in Japanese: `docs/DESIGN.md`, `docs/ROADMAP.md`.

## License

MIT (`LICENSE`).
