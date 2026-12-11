// The plan from above in a corner of the stage and of the MP4 (Hanamichi M2, DESIGN.md 5.3): the dancers where they
// are now (the ones the shot looks at dark, the others grey) and their path since the shot began, the line of
// action dashed between its two dancers, the camera's picture as a fan, and the camera of the shot it is compared
// with in grey. A shot that crosses the line unsaid is red (HM3001), one that says `cross` orange. The same plan as
// `hanamichi plan` draws, for one moment. Knows the clip (`shosa clip`) and the shots of `hanamichi preview`, nothing else.

const RED = '#e0281f', ORANGE = '#ee8a00', GREY = '#8a929c', BLUE = '#2f6fdf', PURPLE = '#7a4fbf';
const INK = '#30343a', OTHER = '#c2c7cf', GRID = '#e6e9ee';

/** The colour of a shot's camera, from how it stands to the line. */
export function statusColor(status) {
  return status === 'crossed' ? RED : status === 'crossedonpurpose' ? ORANGE : status === 'neutral' ? GREY : BLUE;
}

/** The floor the plan shows: every dancer's path and every camera, with room about them (metres; x, z). */
export function planBounds(clip, shots, set) {
  let minX = Infinity, minZ = Infinity, maxX = -Infinity, maxZ = -Infinity;
  const add = (x, z) => { minX = Math.min(minX, x); maxX = Math.max(maxX, x); minZ = Math.min(minZ, z); maxZ = Math.max(maxZ, z); };
  if (set && set.room) {
    add(-set.room.width / 2, -set.room.depth / 2);
    add(set.room.width / 2, set.room.depth / 2);
  }
  const hips = Math.max(0, clip.joints.indexOf('pelvis'));
  for (const figure of clip.figures) {
    for (let f = 0; f < figure.frames.length; f += 5) add(figure.frames[f][hips * 3], figure.frames[f][hips * 3 + 2]);
  }
  for (const shot of shots) {
    add(shot.position[0], shot.position[2]);
    if (shot.frames) for (const p of shot.frames) add(p[0], p[2]);
  }
  if (!isFinite(minX)) { minX = minZ = -3; maxX = maxZ = 3; }
  const pad = 0.8;
  return { minX: minX - pad, minZ: minZ - pad, maxX: maxX + pad, maxZ: maxZ + pad };
}

function hipsAt(clip, figure, frame) {
  const hips = Math.max(0, clip.joints.indexOf('pelvis'));
  const frames = figure.frames;
  const f0 = Math.max(0, Math.min(frames.length - 1, Math.floor(frame))), f1 = Math.min(frames.length - 1, f0 + 1), k = frame - f0;
  const p = frames[f0], q = frames[f1];
  return [p[hips * 3] + (q[hips * 3] - p[hips * 3]) * k, p[hips * 3 + 2] + (q[hips * 3 + 2] - p[hips * 3 + 2]) * k];
}

/** A shot's camera at a second: [x, z] where it stands, [x, z] of what it aims at, and its vertical field of view. */
function poseAt(clip, shot, seconds) {
  if (shot.frames && shot.frames.length > 1) {
    const at = Math.min(Math.max(seconds * clip.fps - shot.firstFrame, 0), shot.frames.length - 1);
    const i = Math.min(Math.floor(at), shot.frames.length - 2), t = at - i;
    const a = shot.frames[i], b = shot.frames[i + 1], v = k => a[k] + (b[k] - a[k]) * t;
    return { at: [v(0), v(2)], aim: [v(3), v(5)], fov: v(9) };
  }
  return { at: [shot.position[0], shot.position[2]], aim: [shot.aim[0], shot.aim[2]], fov: shot.verticalFov };
}

/**
 * The set from above (M3): the walls thick (a window a thin blue line across its gap, a door a brown one), the set
 * pieces as grey boxes, the props where they are at the frame (a dot).
 */
function drawSet(ctx, set, map, unit, frame) {
  const room = set.room;
  if (room) {
    for (const wall of room.walls) {
      const line = (q, color, width) => {
        const a = map(q[0], q[2]), b = map(q[3], q[5]);
        ctx.strokeStyle = color;
        ctx.lineWidth = width * unit;
        ctx.beginPath(); ctx.moveTo(a[0], a[1]); ctx.lineTo(b[0], b[1]); ctx.stroke();
      };
      for (const q of wall.panels) if (q[1] < 0.01 && q[4] > room.height - 0.01) line(q, '#5a616c', 3.5);
      for (const q of wall.windows) line(q, '#7fb2e0', 1.5);
      for (const q of wall.doors) line(q, '#b08a5a', 1.5);
    }
  }
  const footprint = (b, fill) => {
    const yaw = b[6] * Math.PI / 180, c = Math.cos(yaw), s = Math.sin(yaw);
    // The box's across is (cos, -sin), its front (sin, cos), on the floor (x, z).
    const corner = (u, v) => map(b[0] + u * b[3] * c + v * b[5] * s, b[2] - u * b[3] * s + v * b[5] * c);
    const points = [corner(-1, -1), corner(1, -1), corner(1, 1), corner(-1, 1)];
    ctx.fillStyle = fill;
    ctx.strokeStyle = '#9aa1ab';
    ctx.lineWidth = 1 * unit;
    ctx.beginPath();
    points.forEach((p, i) => (i ? ctx.lineTo(p[0], p[1]) : ctx.moveTo(p[0], p[1])));
    ctx.closePath(); ctx.fill(); ctx.stroke();
  };
  for (const shape of set.shapes || []) for (const b of shape.boxes) footprint(b, '#d5d9df');
  for (const prop of set.props || []) {
    const f = prop.frames && prop.frames[Math.max(0, Math.min(prop.frames.length - 1, Math.round(frame)))];
    if (!f) continue;
    const [px, pz] = map(f[0], f[2]);
    ctx.fillStyle = '#aeb7c2';
    ctx.strokeStyle = '#7d8590';
    ctx.lineWidth = 1 * unit;
    ctx.beginPath(); ctx.arc(px, pz, 2.5 * unit, 0, 2 * Math.PI); ctx.fill(); ctx.stroke();
  }
}

/**
 * Draws the plan of `shot` at `seconds` into the square (x, y, size) of a 2D context. `aspect` is the picture's
 * (16:9): the fan's width is the horizontal field of view. `set`: the set of the scene (M3), or nothing.
 */
export function drawPlan(ctx, x, y, size, clip, shots, shot, seconds, bounds, aspect, set) {
  const line = shot.line || null;
  const status = line ? line.status : 'none';
  const loud = status === 'crossed' || status === 'crossedonpurpose';
  ctx.save();
  ctx.fillStyle = 'rgba(255,255,255,0.92)';
  ctx.fillRect(x, y, size, size);
  ctx.beginPath();
  ctx.rect(x, y, size, size);
  ctx.clip();

  const head = Math.round(size * 0.1);   // a strip at the bottom for the words
  const box = size - 8, room = box - head;
  const scale = Math.min(box / (bounds.maxX - bounds.minX), room / (bounds.maxZ - bounds.minZ));
  const left = x + 4 + (box - (bounds.maxX - bounds.minX) * scale) / 2, top = y + 4 + (room - (bounds.maxZ - bounds.minZ) * scale) / 2;
  const map = (px, pz) => [left + (px - bounds.minX) * scale, top + (pz - bounds.minZ) * scale];
  const unit = size / 220;   // the plan was drawn for 220 pixels

  // A one-metre grid; the audience at the bottom.
  ctx.strokeStyle = GRID;
  ctx.lineWidth = 1 * unit;
  for (let k = Math.ceil(bounds.minX); k <= bounds.maxX; k++) {
    const [px] = map(k, 0);
    ctx.beginPath(); ctx.moveTo(px, y); ctx.lineTo(px, y + size - head); ctx.stroke();
  }
  for (let k = Math.ceil(bounds.minZ); k <= bounds.maxZ; k++) {
    const [, pz] = map(0, k);
    ctx.beginPath(); ctx.moveTo(x, pz); ctx.lineTo(x + size, pz); ctx.stroke();
  }

  const frame = seconds * clip.fps;
  if (set) drawSet(ctx, set, map, unit, frame);
  const looked = new Set([...(shot.look || []), ...(shot.over ? [shot.over] : [])]);
  const where = {};
  for (const figure of clip.figures) where[figure.name] = hipsAt(clip, figure, frame);

  // The line of action, through its two dancers as they stand now, a metre and a half beyond each.
  if (line && where[line.a] && where[line.b]) {
    const [ax, az] = where[line.a], [bx, bz] = where[line.b];
    const d = Math.hypot(bx - ax, bz - az) || 1, ux = (bx - ax) / d, uz = (bz - az) / d;
    const p = map(ax - ux * 1.5, az - uz * 1.5), q = map(bx + ux * 1.5, bz + uz * 1.5);
    ctx.setLineDash([6 * unit, 4 * unit]);
    ctx.strokeStyle = loud ? statusColor(status) : PURPLE;
    ctx.lineWidth = 2 * unit;
    ctx.beginPath(); ctx.moveTo(p[0], p[1]); ctx.lineTo(q[0], q[1]); ctx.stroke();
    ctx.setLineDash([]);
  }

  // The dancers: the path since the shot began, and where they are.
  const first = Math.max(0, Math.floor(shot.start * clip.fps));
  for (const figure of [...clip.figures].sort((a, b) => looked.has(a.name) - looked.has(b.name))) {
    const shown = looked.has(figure.name);
    ctx.strokeStyle = shown ? '#9aa1ab' : OTHER;
    ctx.lineWidth = (shown ? 1.6 : 1) * unit;
    ctx.beginPath();
    for (let f = first; f <= frame; f += 2) {
      const [px, pz] = map(...hipsAt(clip, figure, f));
      if (f === first) ctx.moveTo(px, pz); else ctx.lineTo(px, pz);
    }
    ctx.stroke();
    const [px, pz] = map(...where[figure.name]);
    ctx.fillStyle = shown ? INK : OTHER;
    ctx.beginPath(); ctx.arc(px, pz, (shown ? 4 : 3) * unit, 0, 2 * Math.PI); ctx.fill();
    if (shown) {
      ctx.font = `${Math.round(9 * unit)}px sans-serif`;
      ctx.textAlign = 'center';
      ctx.fillText(figure.name, px, pz - 7 * unit);
    }
  }

  const fan = (pose, color, width, label) => {
    let hx = pose.aim[0] - pose.at[0], hz = pose.aim[1] - pose.at[1];
    const reach = Math.min(5, Math.max(0.8, Math.hypot(hx, hz)));
    const d = Math.hypot(hx, hz) || 1;
    hx /= d; hz /= d;
    const half = Math.atan(Math.tan(pose.fov / 2 * Math.PI / 180) * aspect), along = reach / Math.cos(half);
    const turn = a => [hx * Math.cos(a) - hz * Math.sin(a), hx * Math.sin(a) + hz * Math.cos(a)];
    const [lx, lz] = turn(-half), [rx, rz] = turn(half);
    const o = map(pose.at[0], pose.at[1]), l = map(pose.at[0] + lx * along, pose.at[1] + lz * along), r = map(pose.at[0] + rx * along, pose.at[1] + rz * along);
    ctx.strokeStyle = ctx.fillStyle = color;
    ctx.lineWidth = width * unit;
    ctx.beginPath(); ctx.moveTo(l[0], l[1]); ctx.lineTo(o[0], o[1]); ctx.lineTo(r[0], r[1]); ctx.closePath(); ctx.stroke();
    ctx.beginPath(); ctx.arc(o[0], o[1], (width + 2) * unit, 0, 2 * Math.PI); ctx.fill();
    if (label) {
      const b = map(pose.at[0] - hx * (12 * unit / scale + 0.05), pose.at[1] - hz * (12 * unit / scale + 0.05));
      ctx.font = `bold ${Math.round(11 * unit)}px sans-serif`;
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(label, b[0], b[1]);
      ctx.textBaseline = 'alphabetic';
    }
  };
  const before = line && line.against != null ? shots.find(s => s.shot === line.against) : null;
  if (before && before !== shot) fan(poseAt(clip, before, before.end - 1e-6), OTHER, 1.4, String(before.shot));
  fan(poseAt(clip, shot, seconds), statusColor(status), 2, String(shot.shot));

  // The words: how the shot stands to the line, and the other problems of film grammar.
  const problems = (shot.problems || []).filter(c => c !== 'HM3001');
  const words = (line ? line.text : 'no line of action') + (problems.length ? '  ' + problems.join(' ') : '');
  ctx.fillStyle = loud ? statusColor(status) : '#6b7280';
  ctx.font = `${loud ? 'bold ' : ''}${Math.round(10 * unit)}px sans-serif`;
  ctx.textAlign = 'left';
  ctx.fillText(words, x + 6 * unit, y + size - head / 2 + 3 * unit, size - 12 * unit);
  ctx.restore();

  ctx.strokeStyle = status === 'crossed' ? RED : status === 'crossedonpurpose' ? ORANGE : '#30343a88';
  ctx.lineWidth = (status === 'crossed' ? 4 : 1.5) * unit;
  ctx.strokeRect(x + ctx.lineWidth / 2, y + ctx.lineWidth / 2, size - ctx.lineWidth, size - ctx.lineWidth);
}
