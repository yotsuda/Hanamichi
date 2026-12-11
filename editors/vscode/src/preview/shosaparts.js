// Shosa's characters (Shosa's DESIGN.md 152, Hanamichi's DESIGN.md 3.3.2): what dresses the dancers' VRM characters in a clip
// of `shosa clip` and poses them at every frame (the bones' turns, hands brought together, the face, the fingers, the eyes,
// a mic, the juggling props) is Shosa's. The page uses the part the Shosa extension gives (its dist/characters.js, named
// by the extension in the page's <meta name="shosa-characters">), so what Shosa mends reaches Hanamichi's films without a
// copy; it starts with Hanamichi's own copy (./shosa/, made by tools\sync-shosa-preview.ps1) and changes over once Shosa's
// is loaded, if its version is one this page knows. Without Shosa, or with another version, the copy stays.
import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import * as VRM from '@pixiv/three-vrm';
import { createCharacters as ownCharacters } from './shosa/characters.js';
import { createJuggle as ownJuggle } from './shosa/juggle.js';

/** The version of Shosa's characters this page is written for. */
const KNOWN = 1;

/**
 * The characters and the juggling props, as the page calls them: their calls go to Hanamichi's own copy until Shosa's part is
 * loaded, and to it from then on. What the page has told the characters (the files dressed, the characters' bytes, shown
 * or not) is told again to Shosa's when it takes over. `source()` says which is in use.
 */
export function shosaParts(scene, changed) {
  let characters = ownCharacters(scene, changed);
  let juggle = ownJuggle(scene);
  let source = 'hanamichi';
  const told = { dress: null, files: new Map(), visible: null };
  const calls = target => new Proxy({}, {
    get: (_, name) => (...args) => {
      if (target() === characters) {
        if (name === 'dress') told.dress = args;
        else if (name === 'clear') told.dress = null;
        else if (name === 'setFile') told.files.set(args[0], args);
        else if (name === 'setVisible') told.visible = args;
      }
      return target()[name](...args);
    },
  });
  const url = document.querySelector('meta[name="shosa-characters"]')?.getAttribute('content');
  if (url) {
    globalThis.ShosaCharactersDeps = { three: THREE, GLTFLoader: { GLTFLoader }, vrm: VRM };
    const tag = document.createElement('script');
    tag.src = url;
    tag.onload = () => {
      const lib = globalThis.ShosaCharacters;
      if (!lib || lib.version !== KNOWN) {
        console.warn(`Shosa's characters are version ${lib?.version}, this page knows ${KNOWN}: Hanamichi's own copy is used.`);
        return;
      }
      try {
        const next = lib.createCharacters(scene, changed), nextJuggle = lib.createJuggle(scene);
        characters.clear();
        juggle.clear();
        characters = next;
        juggle = nextJuggle;
        source = 'shosa';
        if (told.visible) characters.setVisible(...told.visible);
        if (told.dress) characters.dress(...told.dress);
        for (const args of told.files.values()) characters.setFile(...args);
        changed();
      } catch (error) {
        console.warn(`Shosa's characters did not start, Hanamichi's own copy is used: ${error}`);
      }
    };
    tag.onerror = () => console.warn(`Shosa's characters were not found at ${url}: Hanamichi's own copy is used.`);
    document.head.appendChild(tag);
  }
  return { characters: calls(() => characters), juggle: calls(() => juggle), source: () => source };
}
