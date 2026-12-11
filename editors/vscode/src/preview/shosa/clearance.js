// Copied from Shosa (editors/vscode/src/preview/clearance.js, 51cafe7 2026-12-11) by tools\sync-shosa-preview.ps1: do not edit.
// Arms kept out of the character's body (DESIGN.md 116). The movement is solved on Shosa's own figure (1.7 m,
// a slim trunk) and only the bones' turns are put on the character: a character with a thicker trunk, a big
// head or puffed sleeves gets its arms through its body where the figure's were clear. Here, once when the
// character is read, its trunk and head are measured from its mesh (as it stands at rest); then every frame,
// after the turns are put on, an arm that is inside them is turned out at the shoulder, by as little as clears
// it. Only the preview's character changes: the movement and what is exported stay as solved.
//
// The trunk is a chain of capsules with an elliptic cross-section (wider side to side than front to back),
// from the hips up to the neck, one per bone; the head is a sphere. Each is fixed to its bone, so it bends,
// leans and turns with the body. The arm is tested along the elbow half of the upper arm (the half at the
// shoulder is joined to the trunk) and the forearm to the wrist, each with its own thickness. The hand is not:
// a hand is often where the words put it on the body (`chin`, `chest`).
import * as THREE from 'three';

const TRUNK = ['hips', 'spine', 'chest', 'upperChest', 'neck'];
const MARGIN = 0.005;          // metres of air left between arm and body
const PASSES = 4;
// The elbow and the forearm. Not the upper arm short of the elbow: the shoulder joint is itself inside the
// trunk as measured (the trunk's mesh runs out over it), so points near it are never clear, and turning the
// arm for them raised it ever higher (DESIGN.md 116.2).
const SAMPLES = [['upper', 1], ['lower', 0.25], ['lower', 0.5], ['lower', 0.75], ['lower', 1]];
/** The most an arm is turned out in a frame: past it the arm is left as it is rather than thrown about. */
const MOST = 30 * Math.PI / 180;

const v1 = new THREE.Vector3(), v2 = new THREE.Vector3(), v3 = new THREE.Vector3();
const qa = new THREE.Quaternion(), qb = new THREE.Quaternion();

/** The axes of a segment from a to b turned as its bone is: u along it, side across the body, front out of the chest. */
function frame(a, b, boneQuaternion) {
  const u = new THREE.Vector3().subVectors(b, a);
  const length = u.length();
  u.divideScalar(length || 1);
  const side = new THREE.Vector3(1, 0, 0).applyQuaternion(boneQuaternion);
  const front = new THREE.Vector3().crossVectors(side, u).normalize();
  side.crossVectors(u, front).normalize();
  return { u, side, front, length };
}

function percentile(values, p) {
  if (values.length === 0) return 0;
  const sorted = Float64Array.from(values).sort();
  return sorted[Math.min(sorted.length - 1, Math.floor(p * sorted.length))];
}

/**
 * The trunk, head and arms of a character, measured once as it stands at rest (its scene unscaled):
 * null when it has not the bones to do it with.
 */
export function measureBody(vrm) {
  const humanoid = vrm.humanoid;
  const node = name => humanoid.getNormalizedBoneNode(name);
  const trunk = TRUNK.filter(node);
  if (trunk.length < 2 || !node('head')) return null;
  vrm.scene.updateMatrixWorld(true);

  // Which humanoid bone each bone of the file belongs to: itself, or its nearest humanoid ancestor (a skirt to the
  // hips, a bust to the chest, hair to the head, a sleeve to the arm).
  const named = new Map();
  for (const name of [...trunk, 'head', 'leftUpperArm', 'leftLowerArm', 'leftHand', 'rightUpperArm', 'rightLowerArm', 'rightHand',
    'leftUpperLeg', 'rightUpperLeg', 'leftShoulder', 'rightShoulder']) {
    const raw = humanoid.getRawBoneNode(name);
    if (raw) named.set(raw, name);
  }
  const owner = bone => {
    for (let b = bone; b; b = b.parent) if (named.has(b)) return named.get(b);
    return null;
  };

  const at = name => node(name).getWorldPosition(new THREE.Vector3());
  const turned = name => node(name).getWorldQuaternion(new THREE.Quaternion());
  const segments = [];
  for (let i = 0; i + 1 < trunk.length; i++) {
    segments.push({ from: trunk[i], to: trunk[i + 1], ...frame(at(trunk[i]), at(trunk[i + 1]), turned(trunk[i])), a: at(trunk[i]), xs: [], zs: [] });
  }
  const arms = {};
  for (const side of ['left', 'right']) {
    const s = at(side + 'UpperArm'), e = at(side + 'LowerArm'), w = node(side + 'Hand') ? at(side + 'Hand') : null;
    if (!w) continue;
    arms[side] = { upper: { a: s, b: e, rs: [] }, lower: { a: e, b: w, rs: [] } };
  }
  const head = { members: [] };

  const p = new THREE.Vector3();
  vrm.scene.traverse(object => {
    if (!object.isSkinnedMesh) return;
    const geometry = object.geometry;
    const position = geometry.attributes.position, index = geometry.attributes.skinIndex, weight = geometry.attributes.skinWeight;
    if (!position || !index || !weight) return;
    const bones = object.skeleton.bones.map(owner);
    // Every few vertices is enough for a measure, and keeps a large model quick to read.
    const step = Math.max(1, Math.floor(position.count / 40000));
    for (let i = 0; i < position.count; i += step) {
      let best = 0, bestWeight = -1;
      for (let k = 0; k < 4; k++) {
        const wk = weight.getComponent(i, k);
        if (wk > bestWeight) { bestWeight = wk; best = index.getComponent(i, k); }
      }
      const name = bones[best];
      if (!name) continue;
      p.fromBufferAttribute(position, i).applyMatrix4(object.matrixWorld);
      if (TRUNK.includes(name)) {
        // The segment it lies along (projected inside it): its offset across the body and out of the chest.
        for (const segment of segments) {
          const t = v1.subVectors(p, segment.a).dot(segment.u);
          if (t < 0 || t > segment.length) continue;
          segment.xs.push(Math.abs(v1.dot(segment.side)));
          segment.zs.push(Math.abs(v1.dot(segment.front)));
          break;
        }
      } else if (name === 'head') {
        head.members.push(p.clone());
      } else {
        const m = /^(left|right)(UpperArm|LowerArm)$/.exec(name);
        const arm = m && arms[m[1]] && arms[m[1]][m[2] === 'UpperArm' ? 'upper' : 'lower'];
        if (!arm) continue;
        const axis = v2.subVectors(arm.b, arm.a), length = axis.length();
        axis.divideScalar(length || 1);
        const t = v1.subVectors(p, arm.a).dot(axis);
        if (t < 0.1 * length || t > 0.9 * length) continue;
        arm.rs.push(v1.addScaledVector(axis, -t).length());
      }
    }
  });

  // Most of the trunk is inside (a bust, a collar, a bow, a flared hem stand out): the 80th percentile, not the farthest.
  const trunkShapes = segments.filter(s => s.xs.length >= 20).map(s => ({
    from: s.from, to: s.to,
    rx: percentile(s.xs, 0.8), rz: percentile(s.zs, 0.8),
  }));
  if (trunkShapes.length === 0) return null;

  // The head: the vertices the head bone moves that are above the neck (face and skull). Much hair is often
  // moved by the head bone itself and hangs to the waist or below: below the neck it is left out, and above
  // it the middle (medians) and the 70th percentile are taken, which twin tails and ahoge do not pull out.
  let headShape = null;
  const neckTop = at('head').y;
  const skull = head.members.filter(q => q.y >= neckTop - 0.02);
  if (skull.length >= 20) {
    const middle = axis => percentile(skull.map(q => q[axis]), 0.5);
    const centre = new THREE.Vector3(middle('x'), middle('y'), middle('z'));
    const radius = percentile(skull.map(q => q.distanceTo(centre)), 0.7);
    // Where the centre is from the head bone, in the bone's own axes (it turns with the head).
    const local = centre.clone().sub(at('head')).applyQuaternion(turned('head').invert());
    // The skull's own points from that centre, in the bone's axes (every few of them): where its surface is in any one
    // direction, for a hand a word puts at the head (touch.js, DESIGN.md 122).
    const inverse = turned('head').invert();
    const every = Math.max(1, Math.floor(skull.length / 3000));
    const points = new Float32Array(Math.ceil(skull.length / every) * 3);
    for (let i = 0, j = 0; i < skull.length; i += every, j += 3) {
      v1.subVectors(skull[i], centre).applyQuaternion(inverse);
      points[j] = v1.x; points[j + 1] = v1.y; points[j + 2] = v1.z;
    }
    headShape = { local, radius, points, mouth: measureMouth(node, at, turned, head.members), ...measureFace(node, at, turned, head.members) };
  }

  const armShapes = {};
  for (const [side, arm] of Object.entries(arms)) {
    armShapes[side] = {
      upper: Math.max(0.02, percentile(arm.upper.rs, 0.5)),
      lower: Math.max(0.015, percentile(arm.lower.rs, 0.5)),
    };
  }
  return { trunk: trunkShapes, head: headShape, arms: armShapes };
}

/**
 * Where the mouth is on the face, in the head bone's own axes (for a mic, DESIGN.md 117): null when it cannot be
 * found. At rest the character faces +z. Its height is 0.4 of the way from the head bone (the top of the neck) up
 * to the eyes; it is on the face's surface there, the front of the head's own vertices down the middle (the hair
 * of the fringe is above it, the locks at the sides are not in the middle).
 */
function measureMouth(node, at, turned, members) {
  const base = at('head');
  const eyes = ['leftEye', 'rightEye'].filter(node).map(at);
  const eyeY = eyes.length ? eyes.reduce((s, e) => s + e.y, 0) / eyes.length : base.y + 0.1;
  if (eyeY <= base.y) return null;
  const y = base.y + 0.4 * (eyeY - base.y);
  for (const width of [0.015, 0.03]) {
    const front = members.filter(q => Math.abs(q.y - y) < width && Math.abs(q.x - base.x) < width).map(q => q.z);
    if (front.length >= 3) {
      const point = new THREE.Vector3(base.x, y, percentile(front, 0.95));
      return point.sub(base).applyQuaternion(turned('head').invert());
    }
  }
  return null;
}

/**
 * The chin and the brow on the face, in the head bone's own axes (for a hand a word puts there, touch.js, DESIGN.md
 * 122): `chin` is the front of the face at its lowest (the head's own vertices down the middle end there: the neck is
 * the neck bone's), `brow` its front as far above the eyes as 0.7 of the way from the mouth up to them (the fringe is
 * there, and the hand goes before it). Either is null when it cannot be found. At rest the character faces +z.
 */
function measureFace(node, at, turned, members) {
  const base = at('head');
  const eyes = ['leftEye', 'rightEye'].filter(node).map(at);
  if (!eyes.length) return { chin: null, brow: null };
  const eyeY = eyes.reduce((s, e) => s + e.y, 0) / eyes.length, eyeZ = eyes.reduce((s, e) => s + e.z, 0) / eyes.length;
  if (eyeY <= base.y) return { chin: null, brow: null };
  const local = point => point.sub(base).applyQuaternion(turned('head').invert());
  const mouthY = base.y + 0.4 * (eyeY - base.y);
  let chin = null, brow = null;
  for (const width of [0.015, 0.03]) {
    // The face down the middle, from the eyes down (not the hair behind: no further back than the eyes are).
    // (Nor the locks that hang before the chest: nothing far below the top of the neck.)
    const strip = members.filter(q => Math.abs(q.x - base.x) < width && q.y < eyeY && q.y > base.y - 0.04 && q.z > eyeZ - 0.03);
    if (!chin && strip.length >= 6) {
      const low = percentile(strip.map(q => q.y), 0.05);
      const front = strip.filter(q => q.y < low + 0.015).map(q => q.z);
      if (front.length >= 2) chin = local(new THREE.Vector3(base.x, low, percentile(front, 0.95)));
    }
    const browY = eyeY + 0.7 * (eyeY - mouthY);
    const above = members.filter(q => Math.abs(q.y - browY) < width && Math.abs(q.x - base.x) < 2 * width).map(q => q.z);
    if (!brow && above.length >= 3) brow = local(new THREE.Vector3(base.x, browY, percentile(above, 0.95)));
  }
  return { chin, brow };
}

/**
 * Turns each arm out at the shoulder until it is clear of the trunk and head, by as little as does it.
 * The bones are the character's normalized ones, posed this frame; `size` is the scene's scale.
 */
export function keepArmsOut(vrm, body, size, swings = null) {
  if (!body) return;
  const node = name => vrm.humanoid.getNormalizedBoneNode(name);
  for (const side of ['left', 'right']) {
    const thickness = body.arms[side];
    const upperArm = node(side + 'UpperArm'), lowerArm = node(side + 'LowerArm'), hand = node(side + 'Hand');
    if (!thickness || !upperArm || !lowerArm || !hand) continue;
    // First the elbow is swung round the line from the shoulder to the wrist: the hand stays where the words put
    // it (on the chin, on the chest, in the other hand), and only the elbow and forearm find their way round the body.
    // By the angle worked out for the whole clip beforehand when there is one (elbowSwings), else found now.
    const swing = swings ? swings[side] : elbowSwing(vrm, body, size, side, 0);
    if (swing) turnElbow(vrm, side, swing);
    // What that cannot clear (an arm hanging straight down has no elbow to swing), the arm turned out at the shoulder:
    // by the turn worked out for the whole clip and smoothed when there is one (found frame by frame, the deepest point
    // of the arm went from one place to another and the hand jumped 10 cm in a frame), else found now.
    const out = swings && swings.out ? swings.out[side] : null;
    if (out) {
      upperArm.quaternion.premultiply(out);
      continue;
    }
    if (!globalThis.shosaNoTurnOut) turnOut(vrm, body, size, side);
  }
}

/**
 * Turns an arm (its elbow already swung) out at the shoulder until it is clear of the trunk and head, by as little as does
 * it and no more than MOST. Returns the turn as put on the upper arm's own turn (premultiplied), or null for none.
 */
function turnOut(vrm, body, size, side, posed = null) {
  const node = name => vrm.humanoid.getNormalizedBoneNode(name);
  const thickness = body.arms[side];
  const upperArm = node(side + 'UpperArm'), lowerArm = node(side + 'LowerArm'), hand = node(side + 'Hand');
  if (!thickness || !upperArm || !lowerArm || !hand) return null;
  const before = upperArm.quaternion.clone();
  posed ??= poseBody(vrm, body, size);
  {
    let turnedBy = 0;
    for (let pass = 0; pass < PASSES && turnedBy < MOST; pass++) {
      refresh(vrm);
      const shoulder = upperArm.getWorldPosition(new THREE.Vector3());
      const elbow = lowerArm.getWorldPosition(new THREE.Vector3());
      const wrist = hand.getWorldPosition(new THREE.Vector3());
      const deepest = deepestPoint(posed, side, shoulder, elbow, wrist, thickness);
      if (!deepest) break;
      // Move that point of the arm out along the body's normal, turning the whole arm about the shoulder.
      const lever = v1.subVectors(deepest.point, shoulder);
      const reach = lever.length();
      const axis = v2.crossVectors(lever, deepest.normal);
      if (reach < 1e-4 || axis.lengthSq() < 1e-10) break;
      axis.normalize();
      const angle = Math.min(Math.atan2(deepest.depth + MARGIN * size, reach), MOST - turnedBy);
      turnedBy += angle;
      // The turn in the world, put on the bone as a turn relative to its parent.
      qa.setFromAxisAngle(axis, angle);
      const parent = upperArm.parent.getWorldQuaternion(qb);
      const world = upperArm.getWorldQuaternion(new THREE.Quaternion());
      upperArm.quaternion.copy(parent.invert().multiply(qa).multiply(world));
    }
  }
  return upperArm.quaternion.clone().multiply(before.invert());
}

/** How far the elbow may be swung each way, and in what steps. */
const SWING_MOST = 90, SWING_STEP = 5;
/**
 * How much further the other way round has to be before the elbow is swung that way instead of the way it went the
 * frame before: found afresh every frame, the smallest swing went up one frame and down the next (the user: the elbows
 * flapped in Mills' Mess).
 */
const SWING_KEEP = 30;
/** Over how many frames either side a swing is held and eased in and out (elbowSwings). */
const SWING_HOLD = 3, SWING_EASE = 3;

/**
 * The angle (radians) to swing the elbow round the shoulder–wrist line by: the smallest that clears the arm (or, if
 * none does, the one that leaves it least inside), on the side of `before` (the last frame's) unless the other side is
 * much smaller. 0 when the arm is clear or has no elbow to swing. The arm is as posed, not yet swung.
 */
export function elbowSwing(vrm, body, size, side, before, posed = null) {
  const node = name => vrm.humanoid.getNormalizedBoneNode(name);
  const thickness = body.arms[side];
  const upperArm = node(side + 'UpperArm'), lowerArm = node(side + 'LowerArm'), hand = node(side + 'Hand');
  if (!thickness || !upperArm || !lowerArm || !hand) return 0;
  refresh(vrm);
  posed ??= poseBody(vrm, body, size);
  const shoulder = upperArm.getWorldPosition(new THREE.Vector3());
  const elbow = lowerArm.getWorldPosition(new THREE.Vector3());
  const wrist = hand.getWorldPosition(new THREE.Vector3());
  const first = deepestPoint(posed, side, shoulder, elbow, wrist, thickness);
  if (!first) return 0;
  const axis = new THREE.Vector3().subVectors(wrist, shoulder);
  if (axis.lengthSq() < 1e-8) return 0;
  axis.normalize();
  // An arm almost straight has nothing to swing: the elbow is on the line.
  if (v1.subVectors(elbow, shoulder).cross(axis).length() < 0.01 * size) return 0;

  const turn = new THREE.Quaternion(), swung = new THREE.Vector3();
  // Each way round: the smallest swing that clears, else the one least inside.
  const ways = [1, -1].map(sign => {
    let best = { angle: 0, depth: first.depth };
    for (let k = 1; k <= SWING_MOST / SWING_STEP && best.depth > 0; k++) {
      const angle = sign * k * SWING_STEP * Math.PI / 180;
      turn.setFromAxisAngle(axis, angle);
      swung.subVectors(elbow, shoulder).applyQuaternion(turn).add(shoulder);
      const found = deepestPoint(posed, side, shoulder, swung, wrist, thickness);
      const depth = found ? found.depth : 0;
      if (depth < best.depth - 1e-4) best = { angle, depth };
    }
    return best;
  });
  const keep = SWING_KEEP * Math.PI / 180;
  const score = way => way.depth * 100 + Math.abs(way.angle);   // clearing first, then the smaller swing
  const [own, other] = before < 0 ? [ways[1], ways[0]] : [ways[0], ways[1]];
  // The way it went before, unless the other clears where it does not, or is much the smaller swing.
  if (before !== 0 && !(own.depth > 1e-4 && other.depth < own.depth - 1e-4) && Math.abs(own.angle) <= Math.abs(other.angle) + keep) return own.angle;
  return score(ways[0]) <= score(ways[1]) ? ways[0].angle : ways[1].angle;
}

/**
 * The elbows' swings at every frame of a clip, worked out once (`pose(f)` poses the character at frame f as solved,
 * without its arms kept out): each frame on the side the frame before went, then every swing held a few frames either
 * side and eased in and out, so an elbow moves round the body in one sweep and does not flap. { left, right } per frame.
 *
 * After an edit only the frames it moved are worked out again (DESIGN.md 120): `was` is what this gave for the movement
 * before the edit (the same character and size; of however many frames: a frame it had not is dirty) and `dirty[f]`
 * is 1 where frame f is posed otherwise than it was. A frame is posed and tested again where it is dirty, or where what it depends on came out otherwise
 * (the swing of the frame before, its own eased swing); everything else is taken from `was`. What comes out is what
 * working it all out gives (harness-perf.html compares). The smoothing is done whole: it is arithmetic.
 */
export function elbowSwings(vrm, body, size, count, pose, was = null, dirty = null) {
  if (!was || !dirty) was = dirty = null;
  const raw = { left: new Float64Array(count), right: new Float64Array(count) };
  let moved = true;   // whether the frame before came out otherwise than it was
  for (let f = 0; f < count; f++) {
    if (was && !dirty[f] && !moved) {
      raw.left[f] = was.raw.left[f];
      raw.right[f] = was.raw.right[f];
      continue;
    }
    pose(f);
    const posed = poseBody(vrm, body, size);
    for (const side of ['left', 'right']) raw[side][f] = elbowSwing(vrm, body, size, side, f > 0 ? raw[side][f - 1] : 0, posed);
    moved = !was || raw.left[f] !== was.raw.left[f] || raw.right[f] !== was.raw.right[f];
  }
  const eased = { left: new Float64Array(count), right: new Float64Array(count) };
  for (const side of ['left', 'right']) {
    // Held: the largest swing within a few frames, on its own side.
    const held = new Float64Array(count);
    for (let f = 0; f < count; f++) {
      let most = 0;
      for (let g = Math.max(0, f - SWING_HOLD); g <= Math.min(count - 1, f + SWING_HOLD); g++) if (Math.abs(raw[side][g]) > Math.abs(most)) most = raw[side][g];
      held[f] = most;
    }
    // Eased: a Gaussian over a few frames.
    for (let f = 0; f < count; f++) {
      let sum = 0, weight = 0;
      for (let g = Math.max(0, f - 2 * SWING_EASE); g <= Math.min(count - 1, f + 2 * SWING_EASE); g++) {
        const w = Math.exp(-0.5 * ((g - f) / SWING_EASE) ** 2);
        sum += held[g] * w;
        weight += w;
      }
      eased[side][f] = sum / weight;
    }
  }
  // Then the turns out at the shoulder, each frame posed and its elbows swung as eased, smoothed the same way.
  const turns = { left: [], right: [] };
  for (let f = 0; f < count; f++) {
    if (was && !dirty[f] && eased.left[f] === was.left[f] && eased.right[f] === was.right[f]) {
      turns.left.push(was.turns.left[f]);
      turns.right.push(was.turns.right[f]);
      continue;
    }
    pose(f);
    const posed = poseBody(vrm, body, size);
    for (const side of ['left', 'right']) {
      if (eased[side][f]) turnElbow(vrm, side, eased[side][f]);
      turns[side].push(globalThis.shosaNoTurnOut ? new THREE.Quaternion() : turnOut(vrm, body, size, side, posed) ?? new THREE.Quaternion());
    }
  }
  // A test page sees how far each arm was turned out, degrees per frame, before and after smoothing.
  const degrees = q => 2 * Math.acos(Math.min(1, Math.abs(q.w))) * 180 / Math.PI;
  const out = { left: [], right: [] };
  for (const side of ['left', 'right']) {
    // Held as the swings are: the largest turn within a few frames (a turn needed for one frame, smoothed, was too small
    // to keep the arm out there).
    const held = [];
    for (let f = 0; f < count; f++) {
      let most = turns[side][f];
      for (let g = Math.max(0, f - SWING_HOLD); g <= Math.min(count - 1, f + SWING_HOLD); g++) if (degrees(turns[side][g]) > degrees(most)) most = turns[side][g];
      held.push(most);
    }
    for (let f = 0; f < count; f++) {
      // A Gaussian of the quaternions, each on the same side of the sphere as this frame's.
      const sum = new THREE.Vector4(), mine = held[f];
      for (let g = Math.max(0, f - 2 * SWING_EASE); g <= Math.min(count - 1, f + 2 * SWING_EASE); g++) {
        const q = held[g], w = Math.exp(-0.5 * ((g - f) / SWING_EASE) ** 2) * (q.dot(mine) < 0 ? -1 : 1);
        sum.x += q.x * w; sum.y += q.y * w; sum.z += q.z * w; sum.w += q.w * w;
      }
      out[side].push(new THREE.Quaternion(sum.x, sum.y, sum.z, sum.w).normalize());
    }
  }
  if (globalThis.shosaTurnOutLog) globalThis.shosaTurnOutLog.push({ raw: { left: turns.left.map(degrees), right: turns.right.map(degrees) }, out: { left: out.left.map(degrees), right: out.right.map(degrees) } });
  // `raw` and `turns` are kept for the next edit to go on from.
  return { ...eased, out, raw, turns };
}

/**
 * Brings the world matrices of the character's own (normalized) bones up to date: all that is read here. The whole
 * scene — its meshes, its hair and skirt bones — took most of the time of working a clip out (DESIGN.md 120).
 */
export function refresh(vrm) {
  const root = vrm.humanoid.normalizedHumanBonesRoot;
  if (root) root.updateWorldMatrix(true, true);
  else vrm.scene.updateMatrixWorld(true);
}

/**
 * The body's shapes where the character's bones have them now: the trunk's segments and the head's centre. The arms
 * move in a frame (an elbow tried at every angle, an arm turned out); the trunk and the head do not, so they are
 * placed once for it.
 */
function poseBody(vrm, body, size) {
  const node = name => vrm.humanoid.getNormalizedBoneNode(name);
  refresh(vrm);
  const trunk = body.trunk.map(shape => {
    const a = node(shape.from).getWorldPosition(new THREE.Vector3());
    const b = node(shape.to).getWorldPosition(new THREE.Vector3());
    return { shape, a, axes: frame(a, b, node(shape.from).getWorldQuaternion(qb)) };
  });
  let head = null;
  if (body.head) {
    const bone = node('head');
    head = { radius: body.head.radius, centre: body.head.local.clone().multiplyScalar(size).applyQuaternion(bone.getWorldQuaternion(qb)).add(bone.getWorldPosition(new THREE.Vector3())) };
  }
  return { trunk, head, size };
}

/** Swings the elbow round the shoulder–wrist line by `angle`, keeping the hand where it was and turned as it was. */
function turnElbow(vrm, side, angle) {
  const node = name => vrm.humanoid.getNormalizedBoneNode(name);
  const upperArm = node(side + 'UpperArm'), hand = node(side + 'Hand');
  refresh(vrm);
  const shoulder = upperArm.getWorldPosition(new THREE.Vector3());
  const wrist = hand.getWorldPosition(new THREE.Vector3());
  const axis = new THREE.Vector3().subVectors(wrist, shoulder);
  if (axis.lengthSq() < 1e-8) return;
  axis.normalize();
  const turn = new THREE.Quaternion();
  // The swing is a turn of the upper arm in the world about the line; the hand is put back as it was turned.
  const handWorld = hand.getWorldQuaternion(new THREE.Quaternion());
  turn.setFromAxisAngle(axis, angle);
  const parent = upperArm.parent.getWorldQuaternion(new THREE.Quaternion());
  const world = upperArm.getWorldQuaternion(new THREE.Quaternion());
  upperArm.quaternion.copy(parent.invert().multiply(turn).multiply(world));
  upperArm.updateMatrixWorld(true);
  const handParent = hand.parent.getWorldQuaternion(new THREE.Quaternion());
  hand.quaternion.copy(handParent.invert().multiply(handWorld));
}

/** The point of the arm that is farthest inside the body, with the way out and how far: null when the arm is clear. */
function deepestPoint(posed, side, shoulder, elbow, wrist, thickness) {
  const size = posed.size;
  let found = null;
  const consider = (point, depth, normal) => {
    if (depth > 0 && (!found || depth > found.depth)) found = { point: point.clone(), depth, normal: normal.clone() };
  };
  const point = new THREE.Vector3();
  for (const [part, t] of SAMPLES) {
    if (part === 'upper') point.lerpVectors(shoulder, elbow, t);
    else point.lerpVectors(elbow, wrist, t);
    const armRadius = thickness[part] * size;

    for (const { shape, a, axes } of posed.trunk) {
      const offset = v3.subVectors(point, a);
      const along = offset.dot(axes.u);
      if (along < 0 || along > axes.length) continue;
      offset.addScaledVector(axes.u, -along);
      const rx = shape.rx * size + armRadius, rz = shape.rz * size + armRadius;
      const dx = offset.dot(axes.side), dz = offset.dot(axes.front);
      const f = Math.hypot(dx / rx, dz / rz);
      if (f >= 1) continue;
      const out = new THREE.Vector3();
      let depth;
      if (f < 1e-3) {
        // On the axis: out to the arm's own side.
        out.copy(axes.side).multiplyScalar(side === 'left' ? 1 : -1);
        depth = Math.min(rx, rz);
      } else {
        out.copy(axes.side).multiplyScalar(dx / (rx * rx)).addScaledVector(axes.front, dz / (rz * rz)).normalize();
        depth = offset.length() * (1 / f - 1);
      }
      consider(point, depth, out);
    }

    // The wrist end of the forearm is where a word puts the hand against the face (`chin`): for it the head is
    // smaller (70%) and the arm thin, so a hand on the chin stays, and only a hand sunk into the face is pushed out
    // (DESIGN.md 116.2).
    const wristEnd = part === 'lower' && t > 0.5;
    if (posed.head) {
      const offset = v3.subVectors(point, posed.head.centre);
      const distance = offset.length();
      const reach = wristEnd ? 0.7 * posed.head.radius * size : posed.head.radius * size + armRadius;
      if (distance < reach && distance > 1e-4) consider(point, reach - distance, offset.divideScalar(distance));
    }
  }
  return found;
}
