// Copied from Shosa (editors/vscode/src/preview/arms.js, 51cafe7 2026-12-11) by tools\sync-shosa-preview.ps1: do not edit.
// A juggling character's arms solved again on its own body (DESIGN.md 118.12). The movement is solved on Shosa's own
// figure (1.7 m, a slim trunk) and the preview puts its turns on the character; in Mills' Mess the figure's elbows are
// held side to side under the shoulders with the forearms going round (the user), but a character with shorter arms and
// a thicker trunk (a kimono) got its forearms 12-17 cm inside its body, and keeping them out (clearance.js) swung its
// elbows out and in, 0.24 m side to side. Here, while Mills' Mess has the arms, each arm is aimed again: the hand where
// the figure's is from the shoulder, scaled to the character's arm and brought forward by how much thicker its trunk is,
// and the elbow put as the solver puts the figure's (Solver.ElbowOut), but never inside the trunk side to side.
// In takeouts (`followed`, DESIGN.md 118.49) the same, but the elbow pointing as the figure's, not held under the shoulder.
import * as THREE from 'three';
import { refresh } from './clearance.js';

/** The figure's trunk and arm thickness (Solver.TrunkRadius, its arms as the sheet draws them), metres. */
const FIGURE_TRUNK = 0.11, FIGURE_ARM = 0.04;
/** As the solver (Solver.MillsElbowSide, MillsElbowSlack, MillsElbowTurn): metres in from the shoulder, scaled to the arm. */
// The turn is freer than the solver's (0.25): the way the figure's elbow points is not the character's, and held to it
// the elbow stayed in the trunk more often. (With a thick trunk, as Zunko's, the elbow is held at the trunk's side instead,
// further out than this: the place matters only for a slim character.)
const ELBOW_SIDE = -0.05, ELBOW_SLACK = 0.045, ELBOW_TURN = 0.6;
/** Air left between the elbow and the trunk's side, metres (scaled). */
const ELBOW_CLEAR = 0.01;
/** How far in front of the trunk's front the hand is at the least, metres (scaled): room for the forearm to go round. */
const HAND_CLEAR = 0.08;
/** How far out past the trunk's side the hand is let back from in front of it, metres (scaled). */
const BEFORE_TRUNK = 0.45;
/** Takeouts' round: how far the elbow may be behind or before the wrist for the cost of a miss (metres, scaled). */
const PLANE_SLACK = 0.05, PLANE_SIDE_SLACK = 0.015;
const TRUNK_PARTS = new Set(['spine', 'chest', 'upperChest']);const qa = new THREE.Quaternion(), qb = new THREE.Quaternion();

/**
 * Aims a bone so that its child joint goes to `to` (world), turning it by the least that does, and puts its children back
 * as they were turned in the world except the one given (which follows).
 */
function aim(bone, child, to) {
  bone.updateWorldMatrix(true, false);
  const from = bone.getWorldPosition(new THREE.Vector3());
  const now = child.getWorldPosition(new THREE.Vector3()).sub(from);
  const want = to.clone().sub(from);
  if (now.lengthSq() < 1e-10 || want.lengthSq() < 1e-10) return;
  const turn = qa.setFromUnitVectors(now.normalize(), want.normalize());
  const world = bone.getWorldQuaternion(new THREE.Quaternion());
  const parent = bone.parent.getWorldQuaternion(qb);
  bone.quaternion.copy(parent.invert().multiply(turn.multiply(world)));
  bone.updateWorldMatrix(false, true);
}

/**
 * Solves the character's arms again on its body (see above), as much as `weight` (0..1). `figure(name)` is where the
 * figure's joint is (world) at this frame; `body` is clearance.js's measure of the character; `size` its scale.
 * `angles` ({ left, right }, radians round the shoulder–wrist line from where the figure's elbow points) puts each elbow
 * there instead of finding its place in this frame alone (millsAngles smooths them over the clip). Returns the angles
 * it found or used, or null.
 */
export function millsArms(vrm, body, size, figure, weight, angles = null, pull = null, wheel = null, followed = 0, plane = null) {
  if (!body || weight <= 0) return null;
  const found = {};
  const node = name => vrm.humanoid.getNormalizedBoneNode(name);
  refresh(vrm);
  // The character's trunk, side to side and front to back, at its widest about the chest.
  let rx = 0, rz = 0;
  for (const shape of body.trunk) {
    if (!TRUNK_PARTS.has(shape.from)) continue;
    rx = Math.max(rx, shape.rx * size);
    rz = Math.max(rz, shape.rz * size);
  }
  // The figure's frame: across to its left, up, forward (the character faces the same way).
  const fl = figure('leftShoulder'), fr = figure('rightShoulder');
  const left = fl.clone().sub(fr).setY(0).normalize(), up = new THREE.Vector3(0, 1, 0);
  const forward = new THREE.Vector3().crossVectors(left, up).normalize();
  const middle = node('upperChest') ?? node('chest') ?? node('spine');
  const trunkAt = middle ? middle.getWorldPosition(new THREE.Vector3()) : null;

  for (const [side, sign] of [['left', 1], ['right', -1]]) {
    const upper = node(side + 'UpperArm'), lower = node(side + 'LowerArm'), hand = node(side + 'Hand');
    const thickness = body.arms[side];
    if (!upper || !lower || !hand || !thickness) continue;
    const shoulder = upper.getWorldPosition(new THREE.Vector3());
    const elbowNow = lower.getWorldPosition(new THREE.Vector3());
    const wristNow = hand.getWorldPosition(new THREE.Vector3());
    const l1 = shoulder.distanceTo(elbowNow), l2 = elbowNow.distanceTo(wristNow);
    const fs = figure(side + 'Shoulder'), fe = figure(side + 'Elbow'), fw = figure(side + 'Hand');
    const f1 = fs.distanceTo(fe), f2 = fe.distanceTo(fw);
    if (f1 + f2 < 1e-6 || l1 + l2 < 1e-6) continue;
    const k = (l1 + l2) / (f1 + f2);
    const armRadius = thickness.lower * size;
    // How much further out in front the arm has to be than the figure's, for the thicker trunk.
    const ahead = Math.max(0, rz + armRadius - (FIGURE_TRUNK + FIGURE_ARM) * k);

    // The hand: the figure's from its shoulder, scaled, and forward by that much, and at least clear of the trunk's front
    // with room for the forearm; as the character's is, the rest.
    // The windmill's top arm, as the other hand throws from under it, draws its forearm in against the body (the user: the
    // hand pulled in toward the body, the forearm as if against it): the hand is not brought forward for the thicker trunk,
    // and is let in to the trunk's front, the arm's thickness off it, instead of being kept the forearm's room in front.
    const pulled = Math.max(0, Math.min(1, pull?.[side] ?? 0));
    // Takeouts' round (below): not brought forward for the thicker trunk either, so the elbow reaches as far forward as the
    // hand (brought forward, the forearm leaned 18-20 degrees out of the upright plane before the face).
    const planed = Math.max(0, Math.min(1, plane?.[side] ?? 0));
    const target = fw.clone().sub(fs).multiplyScalar(k).add(shoulder).addScaledVector(forward, ahead * (1 - Math.max(pulled, planed)));
    if (trunkAt) {
      // (Only while the hand is before the trunk side to side: out beside it, takeouts' arc out kept the wrist 4-10 cm ahead
      // of the elbow, where the user wants the forearm upright, DESIGN.md 118.49.)
      const beside = Math.abs(target.clone().sub(trunkAt).dot(left)) - (rx + armRadius);
      // (Let go little by little as it goes out: over 6 cm, a hand going out at 2.5 m/s past the trunk's side went 4.5 cm back
      // in one frame, the ball with it; the user, 2026-11-25: its depth hopped.)
      const inFront = Math.max(0, Math.min(1, 1 - beside / (BEFORE_TRUNK * k))), before = inFront * inFront * (3 - 2 * inFront);
      const short = (rz + armRadius + HAND_CLEAR * (1 - pulled) * k - target.clone().sub(trunkAt).dot(forward)) * before;
      if (short > 0) target.addScaledVector(forward, short);
    }
    // The windmill's hand from under the arm goes round its wheel, its elbow held (DESIGN.md 118.34): the elbow where the
    // figure's is from its shoulder, the upper arm scaled to the character's, forward by the thicker trunk; the wrist the
    // forearm's length (the character's) from it the way the figure's is. The cone the forearm sweeps is the figure's.
    const wheeled = Math.max(0, Math.min(1, wheel?.[side] ?? 0));
    // (Turned forward by that much and kept the upper arm's length from the shoulder: moved forward as it was, it was out of
    // the arm's reach, and the elbow hunted for it from frame to frame.)
    const elbowHeld = fe.clone().sub(fs).multiplyScalar(l1 / Math.max(1e-6, f1)).addScaledVector(forward, ahead).setLength(l1).add(shoulder);
    // And out of the trunk (its cross-section an ellipse with the arm's thickness), the upper arm's length kept: held inside
    // it, the elbow was pushed out to the edge by a different way in each frame.
    if (trunkAt && wheel?.[side] > 0) {
      const outwardSide = left.clone().multiplyScalar(sign);
      for (let pass = 0; pass < 3; pass++) {
        const off = elbowHeld.clone().sub(trunkAt);
        const ox = off.dot(outwardSide) / (rx + armRadius + ELBOW_CLEAR * k), oz = off.dot(forward) / (rz + armRadius + ELBOW_CLEAR * k);
        const f = Math.hypot(ox, oz);
        if (f >= 1 || f < 1e-6) break;
        elbowHeld.addScaledVector(outwardSide, off.dot(outwardSide) * (1 / f - 1)).addScaledVector(forward, off.dot(forward) * (1 / f - 1));
        elbowHeld.sub(shoulder).setLength(l1).add(shoulder);
      }
    }
    if (wheeled > 0) target.lerp(elbowHeld.clone().addScaledVector(fw.clone().sub(fe).normalize(), l2), wheeled);
    // Takeouts: the elbow kept at the figure's angle (the user: about 90-100 degrees, the shoulder turning instead): the wrist
    // as far from the shoulder as the character's own arm puts it at that angle (brought forward for the trunk, the elbow
    // opened to 115 degrees).
    if (followed > 0) {
      const bent = fs.clone().sub(fe).angleTo(fw.clone().sub(fe));
      const reach = Math.sqrt(l1 * l1 + l2 * l2 - 2 * l1 * l2 * Math.cos(bent));
      const fromShoulder = target.clone().sub(shoulder);
      if (fromShoulder.lengthSq() > 1e-10) target.copy(shoulder).addScaledVector(fromShoulder.normalize(), reach);
    }
    const wrist = wristNow.clone().lerp(target, weight);

    // The elbow: on its circle round the line from the shoulder to the wrist, side to side as near the solver's place
    // as it goes without turning far from where the figure's points, and never inside the trunk's side.
    const axisLine = wrist.clone().sub(shoulder);
    const distance = THREE.MathUtils.clamp(axisLine.length(), Math.abs(l1 - l2) + 1e-3, l1 + l2 - 1e-4);
    const axis = axisLine.normalize();
    const along = (l1 * l1 - l2 * l2 + distance * distance) / (2 * distance);
    const height = Math.sqrt(Math.max(0, l1 * l1 - along * along));
    const natural = fe.clone().sub(fs).sub(axis.clone().multiplyScalar(fe.clone().sub(fs).dot(axis)));
    if (natural.lengthSq() < 1e-10) natural.copy(up).negate();
    const u = natural.addScaledVector(axis, -natural.dot(axis)).normalize();
    const v = new THREE.Vector3().crossVectors(axis, u);
    const outward = left.clone().multiplyScalar(sign);
    // Side to side from the trunk's middle: the solver's place, but out of the trunk.
    const middleOut = trunkAt ? trunkAt.dot(outward) : 0;
    const wanted = Math.max(shoulder.dot(outward) + (globalThis.shosaElbowSide ?? ELBOW_SIDE) * k, middleOut + rx + armRadius + ELBOW_CLEAR * k);
    const c0 = shoulder.dot(outward) + axis.dot(outward) * along, a = height * u.dot(outward), b = height * v.dot(outward);
    const figureOut = shoulder.dot(outward) + fe.clone().sub(fs).dot(outward) * (l1 / Math.max(1e-6, f1));
    // Inside the trunk (its cross-section an ellipse, the arm's thickness added) costs a great deal: the elbow goes to its
    // side or in front of it, whichever is less far.
    const centre = shoulder.clone().addScaledVector(axis, along), at = new THREE.Vector3();
    const sideR = rx + armRadius, frontR = rz + armRadius;
    const cost = t => {
      const miss = (c0 + a * Math.cos(t) + b * Math.sin(t) - wanted) / (ELBOW_SLACK * k), turn = t / (globalThis.shosaElbowTurn ?? ELBOW_TURN);
      let c = (miss * miss * (1 - followed) + turn * turn) * (1 - wheeled);
      if (wheeled > 0) {
        at.copy(centre).addScaledVector(u, height * Math.cos(t)).addScaledVector(v, height * Math.sin(t));
        c += wheeled * (at.distanceTo(elbowHeld) / (0.01 * k)) ** 2;
      }
      // Takeouts' round (DESIGN.md 118.49): the elbow as far forward as the wrist, the forearm on an upright plane before the
      // face (the user: wiping to and fro as in The Karate Kid's training).
      if (planed > 0) {
        at.copy(centre).addScaledVector(u, height * Math.cos(t)).addScaledVector(v, height * Math.sin(t));
        c += planed * ((at.dot(forward) - wrist.dot(forward)) / (PLANE_SLACK * k)) ** 2;
        // And out from the shoulder as far as the figure's (scaled), first: the elbow goes slowly out all round, never in
        // (the user: the shoulder looked to turn right round; drawn forward alone, the elbow went in 8 cm and leapt out).
        c += planed * ((c0 + a * Math.cos(t) + b * Math.sin(t) - figureOut) / (PLANE_SIDE_SLACK * k)) ** 2;
      }
      if (trunkAt) {
        at.copy(centre).addScaledVector(u, height * Math.cos(t)).addScaledVector(v, height * Math.sin(t)).sub(trunkAt);
        const f = Math.hypot(at.dot(outward) / sideR, at.dot(forward) / frontR);
        if (f < 1) c += ((1 - f) * frontR / (0.005 * k)) ** 2;
      }
      return c;
    };
    let theta = 0;
    if (angles && Number.isFinite(angles[side])) theta = angles[side];
    else {
      let best = Infinity;
      for (let i = -180; i <= 180; i++) {
        const t = i * Math.PI / 180, c = cost(t);
        if (c < best) { best = c; theta = t; }
      }
      // Between the degrees, the bottom of the parabola through the best and its neighbours.
      const step = Math.PI / 180, l = cost(theta - step), m = cost(theta), r = cost(theta + step), curve = l - 2 * m + r;
      if (curve > 1e-12) theta += step * Math.max(-1, Math.min(1, (l - r) / (2 * curve)));
    }
    found[side] = theta;
    const elbow = centre.clone().addScaledVector(u, height * Math.cos(theta)).addScaledVector(v, height * Math.sin(theta));
    elbow.lerp(elbowNow, 1 - weight);

    // The upper arm to the elbow, the forearm to the wrist; the hand turned in the world as it was.
    const handWorld = hand.getWorldQuaternion(new THREE.Quaternion());
    aim(upper, lower, elbow);
    aim(lower, hand, wrist);
    hand.parent.getWorldQuaternion(qb);
    hand.quaternion.copy(qb.invert().multiply(handWorld));
    hand.updateWorldMatrix(false, true);
  }
  return found;
}

/** Over how many frames (a Gaussian's width) Mills' elbow angles are smoothed (millsAngles). */
const ANGLE_EASE = 2;

/**
 * Mills' elbow angles at every frame of a clip, worked out once: found frame by frame (`found(f)`, millsArms's return, or
 * null where Mills' Mess does not have the arms), then smoothed over a few frames. Found afresh in each frame, the elbow
 * went from beside the trunk to before it and back from one frame to the next (the user: the elbows shook).
 * { left, right } per frame, NaN where there is none.
 */
export function millsAngles(count, found) {
  const raw = { left: new Float64Array(count).fill(NaN), right: new Float64Array(count).fill(NaN) };
  for (let f = 0; f < count; f++) {
    const got = found(f);
    if (!got) continue;
    for (const side of ['left', 'right']) {
      if (!Number.isFinite(got[side])) continue;
      // Kept on the same turn as the frame before, so the smoothing does not go the long way round.
      let t = got[side];
      const before = f > 0 ? raw[side][f - 1] : NaN;
      if (Number.isFinite(before)) t = before + Math.atan2(Math.sin(t - before), Math.cos(t - before));
      raw[side][f] = t;
    }
  }
  const eased = { left: new Float64Array(count).fill(NaN), right: new Float64Array(count).fill(NaN) };
  for (const side of ['left', 'right']) {
    for (let f = 0; f < count; f++) {
      if (!Number.isFinite(raw[side][f])) continue;
      let sum = 0, weight = 0;
      for (let g = Math.max(0, f - 3 * ANGLE_EASE); g <= Math.min(count - 1, f + 3 * ANGLE_EASE); g++) {
        if (!Number.isFinite(raw[side][g])) continue;
        const w = Math.exp(-0.5 * ((g - f) / ANGLE_EASE) ** 2);
        sum += raw[side][g] * w;
        weight += w;
      }
      eased[side][f] = sum / weight;
    }
  }
  return eased;
}
