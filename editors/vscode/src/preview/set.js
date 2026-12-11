// The set (Hanamichi M3, DESIGN.md 6.3): the room, the set pieces, the props and the backdrop, as `hanamichi preview` writes
// them (`set` in its JSON). The walls face into the room and are seen from inside only, so the free camera outside
// looks in as into a doll's house; a window is a pale pane the backdrop shows through. A prop is its .glb (the
// extension hands over its bytes) or, until it is read or when there is none, a grey box of its size; where its box is
// at each frame comes with it (a held prop goes with the hand). The backdrop is a picture (equirectangular) on a ball
// far round the set.
import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';

const WALL = 0xe6e1d8, DOOR = 0xb39a78, PIECE = 0xb9bfc7, PROP = 0x98a3b0, FLOOR = 0xf1eee8;

export function createSet(scene, changed) {
  const group = new THREE.Group();
  scene.add(group);
  const loader = new GLTFLoader();
  const files = new Map();   // file -> { gltf } | { texture } | { error }
  let data = null;
  let props = [];            // { data, holder: Group }

  const material = color => new THREE.MeshStandardMaterial({ color, roughness: 0.9, metalness: 0 });

  /** An upright rectangle from corner a to corner c ([x0, y0, z0, x1, y1, z1]), facing `inward`. */
  function pane(q, inward, mat) {
    const width = Math.abs(q[3] - q[0]) + Math.abs(q[5] - q[2]), height = Math.abs(q[4] - q[1]);
    if (width < 1e-4 || height < 1e-4) return null;
    const mesh = new THREE.Mesh(new THREE.PlaneGeometry(width, height), mat);
    mesh.position.set((q[0] + q[3]) / 2, (q[1] + q[4]) / 2, (q[2] + q[5]) / 2);
    mesh.rotation.y = Math.atan2(inward[0], inward[2]);
    return mesh;
  }

  function box(b, mat) {
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(2 * b[3], 2 * b[4], 2 * b[5]), mat);
    mesh.position.set(b[0], b[1], b[2]);
    mesh.rotation.y = b[6] * Math.PI / 180;
    return mesh;
  }

  function clear() {
    for (const child of [...group.children]) {
      group.remove(child);
      child.traverse(o => {
        if (o.geometry) o.geometry.dispose();
        if (o.material && !o.userData.shared) (Array.isArray(o.material) ? o.material : [o.material]).forEach(m => m.dispose());
      });
    }
    props = [];
  }

  const INWARD = { north: [0, 0, 1], south: [0, 0, -1], east: [-1, 0, 0], west: [1, 0, 0] };

  function build(next) {
    data = next || null;
    clear();
    if (!data) return;
    const room = data.room;
    if (room) {
      const floor = new THREE.Mesh(new THREE.PlaneGeometry(room.width, room.depth), material(FLOOR));
      floor.rotation.x = -Math.PI / 2;
      floor.position.y = -0.002;
      group.add(floor);
      if (room.walls.length === 4) {
        // A room closed all round has a ceiling (seen from below only, as the walls from inside); an open set has none.
        const ceiling = new THREE.Mesh(new THREE.PlaneGeometry(room.width, room.depth), new THREE.MeshBasicMaterial({ color: 0xdcd7ce }));
        ceiling.rotation.x = Math.PI / 2;
        ceiling.position.y = room.height;
        group.add(ceiling);
      }
      const wall = material(WALL), door = material(DOOR);
      const glass = new THREE.MeshBasicMaterial({ color: 0xdce7f1, transparent: true, opacity: 0.12, side: THREE.DoubleSide, depthWrite: false });
      for (const w of room.walls) {
        const inward = INWARD[w.side];
        for (const q of w.panels) { const m = pane(q, inward, wall); if (m) group.add(m); }
        for (const q of w.doors) { const m = pane(q, inward, door); if (m) { m.position.add(new THREE.Vector3(...inward).multiplyScalar(0.005)); group.add(m); } }
        for (const q of w.windows) { const m = pane(q, inward, glass); if (m) group.add(m); }
      }
    }
    const piece = material(PIECE);
    // A stage's risers and stairs (M5) are black, as stage decks are.
    const deck = new THREE.MeshStandardMaterial({ color: 0x1a1a1f, roughness: 0.6, metalness: 0 });
    for (const shape of data.shapes ?? []) {
      for (const b of shape.boxes) group.add(box(b, shape.kind === 'riser' || shape.kind === 'stairs' ? deck : piece));
    }
    for (const p of data.props ?? []) {
      const holder = new THREE.Group();
      group.add(holder);
      const entry = { data: p, holder };
      dress(entry);
      props.push(entry);
    }
    const backdrop = data.backdrop && files.get(data.backdrop.file);
    if (backdrop && backdrop.texture) {
      const sky = new THREE.Mesh(backdropBall(), new THREE.MeshBasicMaterial({ map: backdrop.texture, side: THREE.FrontSide, depthWrite: false }));
      sky.material.userData.shared = false;
      sky.rotation.y = backdropRotation(data.backdrop.turn);
      sky.renderOrder = -1;
      group.add(sky);
    }
  }

  /** A prop's model in its holder: the .glb scaled, its box's middle at the holder's origin; else a grey box. */
  function dress(entry) {
    const p = entry.data, holder = entry.holder;
    for (const child of [...holder.children]) holder.remove(child);
    const read = p.file && files.get(p.file);
    if (read && read.gltf) {
      const model = read.gltf.scene.clone(true);
      model.scale.setScalar(p.scale);
      model.position.set(-p.offset[0], -p.offset[1], -p.offset[2]);
      holder.add(model);
    } else {
      holder.add(box([0, 0, 0, p.size[0] / 2, p.size[1] / 2, p.size[2] / 2, 0], material(PROP)));
    }
  }

  /** Every prop where its box is at a frame of the clip (between two frames, the nearer). */
  function pose(frame) {
    for (const { data: p, holder } of props) {
      const frames = p.frames;
      if (!frames || !frames.length) continue;
      const f = frames[Math.max(0, Math.min(frames.length - 1, Math.round(frame)))];
      holder.position.set(f[0], f[1], f[2]);
      holder.rotation.y = f[3] * Math.PI / 180;
    }
  }

  /** The bytes of a prop's .glb or of the backdrop's picture, from the extension. */
  function setFile(file, bytes, error) {
    if (error || !bytes) {
      files.set(file, { error: error || 'not read' });
      return;
    }
    if (/\.(glb|gltf)$/i.test(file)) {
      const buffer = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength);
      loader.parse(buffer, '', gltf => {
        files.set(file, { gltf });
        for (const entry of props) if (entry.data.file === file) dress(entry);
        changed();
      }, e => { files.set(file, { error: String(e && e.message || e) }); });
    } else {
      const url = URL.createObjectURL(new Blob([bytes]));
      new THREE.TextureLoader().load(url, texture => {
        texture.colorSpace = THREE.SRGBColorSpace;
        texture.mapping = THREE.EquirectangularReflectionMapping;
        files.set(file, { texture });
        URL.revokeObjectURL(url);
        build(data);
        changed();
      }, undefined, () => { files.set(file, { error: 'the picture could not be read' }); URL.revokeObjectURL(url); });
    }
  }

  return { build, pose, setFile, any: () => !!data };
}

/**
 * The ball the backdrop is drawn on, seen from inside. three's sphere puts the picture's u from -x through +z, +x, -z,
 * which seen from inside is mirrored; flipped in x, the picture reads left to right as one turns to the right, and
 * the faces turn inward (so FrontSide draws it from inside) (DESIGN.md 6.4.1).
 */
export function backdropBall() {
  const ball = new THREE.SphereGeometry(45, 64, 32);
  ball.scale(-1, 1, 1);
  return ball;
}

/**
 * The ball's turn about the up axis: the picture's middle north (-z, the far wall from the audience) at `turn 0`,
 * and `turn 90` takes it east (+x), as a compass turns (DESIGN.md 6.4.1). Flipped, the middle is at -x before turning.
 */
export function backdropRotation(turn) {
  return -Math.PI / 2 - (turn || 0) * Math.PI / 180;
}

/**
 * The line spoken at a second, if any (the last begun of those still being said), as the subtitle shows it.
 * @returns {{ name: string, text: string } | null}
 */
export function sayAt(says, seconds) {
  let found = null;
  for (const say of says || []) {
    if (say.start <= seconds + 1e-9 && seconds < say.end - 1e-9 && (!found || say.start >= found.start)) found = say;
  }
  return found;
}

/** A subtitle into a 2D context (the MP4's frame): the words at the bottom middle, white with a dark edge, the speaker small above them. */
export function drawSubtitle(ctx, width, height, say) {
  if (!say) return;
  const size = Math.round(height * 0.045);
  ctx.save();
  ctx.textAlign = 'center';
  ctx.textBaseline = 'alphabetic';
  ctx.lineJoin = 'round';
  const y = height * 0.92;
  ctx.font = `${Math.round(size * 0.6)}px sans-serif`;
  ctx.lineWidth = Math.max(2, size * 0.12);
  ctx.strokeStyle = 'rgba(0,0,0,0.75)';
  ctx.fillStyle = '#ffd98a';
  ctx.strokeText(say.name, width / 2, y - size * 1.05);
  ctx.fillText(say.name, width / 2, y - size * 1.05);
  ctx.font = `${size}px sans-serif`;
  ctx.lineWidth = Math.max(3, size * 0.16);
  ctx.fillStyle = '#ffffff';
  ctx.strokeText(say.text, width / 2, y);
  ctx.fillText(say.text, width / 2, y);
  ctx.restore();
}
