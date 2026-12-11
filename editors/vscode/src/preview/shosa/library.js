// Copied from Shosa (editors/vscode/src/preview/library.js, 5b63b6c 2026-12-10) by tools\sync-shosa-preview.ps1: do not edit.
// Shosa's characters as a part another program's page uses (DESIGN.md 152): what dresses VRM characters in a clip of
// `shosa clip` and poses them at every frame — the bones' turns, hands brought together (a clap, a handshake, hands
// held), hands at the head, the face, the fingers, the eyes, a mic, the juggling props. Hanamichi's preview uses it, so
// that what Shosa mends reaches Hanamichi's films without Hanamichi copying it.
//
// Built by build.mjs as dist/characters.js, one script that sets `globalThis.ShosaCharacters`. It does not carry
// three.js or three-vrm: the page that loads it puts its own in `globalThis.ShosaCharactersDeps` first,
//   { three: THREE, GLTFLoader: { GLTFLoader }, vrm: { VRMLoaderPlugin, VRMUtils, … } }
// so that the characters are made of the same three.js as the page's scene. The Shosa extension's API names where
// the script is (`charactersScript`) and its version (`charactersVersion`): a page takes a version it knows.
//
// The API (version 1):
//   createCharacters(scene, changed) → { dress(figures, models), setFile(file, data, error), pose(clip, figures, frame),
//     clear(), any(), problems(), setVisible(on), isDressed(i), palms(i), forearms(i), points(put), report() }
//   createJuggle(scene) → { pose(clip, figures, frame, palms, …), clear(), points(put) }
export { createCharacters } from './characters.js';
export { createJuggle } from './juggle.js';

/** The version of this API: a page that knows another does not use this script. */
export const version = 1;
