// The backdrop's direction (DESIGN.md 6.4.1), by numbers: with the ball and the turn set.js uses, the picture's middle
// (u = 0.5) is north (-z) at turn 0 and east (+x) at turn 90, it is not mirrored (turning right from north, u grows),
// and the faces are wound inward (FrontSide draws them from inside). Run (in editors\vscode): npm test
import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import { backdropBall, backdropRotation } from '../src/preview/set.js';

function uToward(turn, dir) {
  const ball = backdropBall();
  const mesh = new THREE.Mesh(ball);
  mesh.rotation.y = backdropRotation(turn);
  mesh.updateMatrixWorld();
  const p = ball.attributes.position, uv = ball.attributes.uv, v = new THREE.Vector3(), want = new THREE.Vector3(...dir).normalize();
  let best = -2, at = 0;
  for (let i = 0; i < p.count; i++) {
    const d = v.fromBufferAttribute(p, i).applyMatrix4(mesh.matrixWorld).normalize().dot(want);
    if (d > best) { best = d; at = i; }
  }
  return uv.getX(at);
}

test('the middle of the picture is north at turn 0', () => {
  assert.ok(Math.abs(uToward(0, [0, 0, -1]) - 0.5) < 0.02);
});

test('turn 90 takes the middle east', () => {
  assert.ok(Math.abs(uToward(90, [1, 0, 0]) - 0.5) < 0.02);
});

test('not mirrored: turning right from north, u grows', () => {
  assert.ok(uToward(0, [1, 0, -1]) > uToward(0, [0, 0, -1]) + 0.05);
  assert.ok(Math.abs(uToward(0, [1, 0, 0]) - 0.75) < 0.02);
});

test('the faces are wound inward', () => {
  const ball = backdropBall(), idx = ball.index.array, p = ball.attributes.position;
  const a = new THREE.Vector3(), b = new THREE.Vector3(), c = new THREE.Vector3();
  let outward = 0;
  for (let i = 0; i < idx.length; i += 3) {
    a.fromBufferAttribute(p, idx[i]); b.fromBufferAttribute(p, idx[i + 1]); c.fromBufferAttribute(p, idx[i + 2]);
    const n = new THREE.Vector3().crossVectors(b.clone().sub(a), c.clone().sub(a));
    if (n.lengthSq() > 1e-9 && n.dot(a.clone().add(b).add(c)) > 0) outward++;
  }
  assert.equal(outward, 0);
});