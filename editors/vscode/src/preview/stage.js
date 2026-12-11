// The stage and its lights (Hanamichi M5, DESIGN.md 8.3, 8.4), as `hanamichi preview` writes them (`stage` in its JSON): the deck
// (its top the dancers' floor, y 0), the audience's floor below it, the dark back wall and its LED screen, the trusses and
// the fixtures. Hanamichi works out what every fixture gives at every frame (level, colour, the point it aims at, the beam's
// width); this page only shows it: a three.js SpotLight for each fixture (the main few cast shadows), its beam an additive
// cone the haze makes visible, its lens glowing, and the picture through ACES and a bloom. Without a stage the page is as
// before (render() is then the renderer's own).
import * as THREE from 'three';
import { EffectComposer } from 'three/examples/jsm/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/examples/jsm/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/examples/jsm/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/examples/jsm/postprocessing/OutputPass.js';

// From the MToon probe (DESIGN.md 8.3): a VRM is lit at about intensity / distance^decay. So each fixture's intensity is
// its level times its `brightness` (Hanamichi's, by kind: what it puts on what it is aimed at, 1 a face well lit) times its
// distance^DECAY, wherever it hangs.
const DECAY = 1.2;
const SCREEN_GAIN = 0.3;   // an LED wall is bright, but the picture is of the dancers
const BEAM_GAIN = { wash: 0.22, spot: 0.6, moving: 0.85, strobe: 0.3, followspot: 0.45, led: 0.3 };
const PENUMBRA = { wash: 0.6, spot: 0.25, moving: 0.3, strobe: 0.6, followspot: 0.2, led: 0.5 };
const SHADOWS = 4;   // shadow maps are dear: the followspot, then the washes nearest the middle
const STRIDE = 8;    // a fixture's numbers a frame: level, r, g, b, aim x y z, angle

function beamMaterial() {
  return new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide,
    uniforms: { color: { value: new THREE.Color(1, 1, 1) }, strength: { value: 0 } },
    // uv.y is 1 at the cone's tip (the lens) and 0 at its base: the beam fades as it goes; brightest seen side on.
    vertexShader: `varying float vAlong; varying vec3 vN; varying vec3 vV;
      void main(){ vAlong = uv.y; vec4 mv = modelViewMatrix * vec4(position,1.0);
        vN = normalize(normalMatrix * normal); vV = normalize(-mv.xyz); gl_Position = projectionMatrix * mv; }`,
    fragmentShader: `uniform vec3 color; uniform float strength; varying float vAlong; varying vec3 vN; varying vec3 vV;
      void main(){ float edge = pow(abs(dot(vN, vV)), 1.5); float fade = pow(vAlong, 1.6);
        gl_FragColor = vec4(color * strength * edge * fade, 1.0); }`,
  });
}

// The LED surfaces (the floor's pattern, the deck's front strip, the starcloth) are on the screen's channel: they glow in its
// colour and level, pulse with it, and go dark in a blackout. Without a screen, a steady white at GLOW_ALONE.
const GLOW_ALONE = 0.6;
const PATTERN = { stars: 1, rings: 2, tiles: 3, hearts: 4 };

const HASH = `
  float hash(vec2 p){ p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
  vec2 hash2(vec2 p){ float a = hash(p); return vec2(a, hash(p + a + 17.0)); }
  mat2 rot(float a){ float c = cos(a), s = sin(a); return mat2(c, -s, s, c); }`;

// What moves on the song: a flash on every beat and a bigger one on each bar's first beat.
const ACCENTS = `
  float onBeat(){ return exp(-fract(beat) * 5.0); }
  float onBar(){ return exp(-fract(bar) * 6.0); }`;

// The floor's LED pattern, drawn additively just over the deck: x and z in metres from the middle, the song's beat and
// bar. Each pattern is small things all over and one big figure in the middle, both flashing on the beat and the bar.
// A cue that changes the pattern wipes the new one out from the middle in a beat (`wipe` 0 to 1, from `kindFrom`).
function patternMaterial(kind, width, depth) {
  return new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, blending: THREE.AdditiveBlending,
    uniforms: { color: { value: new THREE.Color(1, 1, 1) }, level: { value: 0 }, beat: { value: 0 }, bar: { value: 0 }, time: { value: 0 },
      kind: { value: kind }, kindFrom: { value: kind }, wipe: { value: 1 }, halfSize: { value: new THREE.Vector2(width / 2, depth / 2) } },
    vertexShader: `varying vec2 vP; void main(){ vP = position.xy; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`,
    fragmentShader: `uniform vec3 color; uniform float level, beat, bar, time, wipe; uniform int kind, kindFrom; uniform vec2 halfSize; varying vec2 vP;
      ${HASH}
      ${ACCENTS}
      float dot2(vec2 v){ return dot(v, v); }
      // Signed distances (Inigo Quilez): a five-pointed star of radius r, and a heart 1 high with its tip at 0 0.
      float star5(vec2 p, float r, float rf){
        const vec2 k1 = vec2(0.809016994375, -0.587785252292);
        const vec2 k2 = vec2(-k1.x, k1.y);
        p.x = abs(p.x);
        p -= 2.0 * max(dot(k1, p), 0.0) * k1;
        p -= 2.0 * max(dot(k2, p), 0.0) * k2;
        p.x = abs(p.x);
        p.y -= r;
        vec2 ba = rf * vec2(-k1.y, k1.x) - vec2(0, 1);
        float h = clamp(dot(p, ba) / dot(ba, ba), 0.0, r);
        return length(p - ba * h) * sign(p.y * ba.x - p.x * ba.y);
      }
      float heart(vec2 p){
        p.x = abs(p.x);
        if (p.y + p.x > 1.0) return sqrt(dot2(p - vec2(0.25, 0.75))) - sqrt(2.0) / 4.0;
        return sqrt(min(dot2(p - vec2(0.0, 1.0)), dot2(p - 0.5 * max(p.x + p.y, 0.0)))) * sign(p.x - p.y);
      }
      float line(float d, float w){ return smoothstep(w, 0.0, abs(d)); }
      // The heart in the middle, size across: seen from the audience its lobes are upstage (the plane's +y), its tip downstage.
      float bigHeart(vec2 p, float size){ return heart(p / size + vec2(0.0, 0.5)) * size; }

      float stars(vec2 p){
        vec2 cell = floor(p / 0.45), q = p - (cell + 0.2 + 0.6 * hash2(cell)) * 0.45;
        float r = hash(cell + 3.1), small = 0.0;
        if (r >= 0.35) {
          float s = 0.03 + 0.07 * hash(cell + 9.7);
          float tw = 0.25 + 0.75 * pow(0.5 + 0.5 * sin(6.2832 * (beat * 0.5 + r * 7.0)), 3.0);
          vec2 d = abs(q);
          float core = smoothstep(s, 0.0, length(q));
          float rays = smoothstep(0.012, 0.0, d.x) * smoothstep(s * 3.0, 0.0, d.y) + smoothstep(0.012, 0.0, d.y) * smoothstep(s * 3.0, 0.0, d.x);
          small = (core * 1.6 + rays) * tw * (0.5 + 0.5 * onBeat());
        }
        vec2 gcell = floor(p / 0.05), gq = fract(p / 0.05) - 0.5;
        float glitter = step(0.97, hash(gcell + floor(time * 5.0 + hash(gcell) * 3.0))) * smoothstep(0.3, 0.0, length(gq)) * 0.6;
        // The big star turns slowly and flashes on the bar; a small one inside turns the other way, on the off beats.
        float big = star5(rot(beat * 0.04) * p, 1.75, 0.45);
        float inner = star5(rot(-beat * 0.08) * p, 0.7, 0.45);
        float offBeat = exp(-fract(beat + 0.5) * 5.0);
        return small * smoothstep(0.0, 0.25, big) + glitter
          + line(big, 0.06) * (0.5 + 1.6 * onBar()) + exp(-abs(big) / 0.25) * 0.18 * (0.3 + onBar())
          + step(big, 0.0) * 0.1 * onBar()
          + line(inner, 0.045) * (0.3 + 1.2 * offBeat);
      }
      float rings(vec2 p){
        float d = length(p * vec2(1.0, 1.25));
        float ring = smoothstep(0.045, 0.0, abs(fract(d / 0.7 - beat * 0.5) - 0.5) * 0.7) * (1.3 - 0.25 * d) * (0.6 + 0.4 * onBeat());
        // Twelve spokes turning slowly, every other one lit on each beat; a disc in the middle on the bar.
        float a = atan(p.y, p.x) / 6.2832 * 12.0 + beat * 0.1;
        float lit = mod(floor(a) + floor(beat), 2.0);
        float spoke = smoothstep(0.05, 0.0, abs(fract(a) - 0.5) * 6.2832 / 12.0 * d) * smoothstep(0.5, 1.2, d) * smoothstep(5.0, 2.0, d);
        return ring + spoke * (0.15 + 0.9 * lit * (0.4 + 0.6 * onBeat())) + smoothstep(0.7, 0.0, d) * onBar() * 1.4
          + line(d - 0.75, 0.05) * (0.4 + onBar());
      }
      float tiles(vec2 p){
        vec2 id = floor(p / 0.5), q = fract(p / 0.5);
        float inside = smoothstep(0.03, 0.06, min(min(q.x, 1.0 - q.x), min(q.y, 1.0 - q.y)));
        vec2 c = (id + 0.5) * 0.5;
        float wave = 0.5 + 0.5 * sin(6.2832 * ((id.x + id.y) * 0.11 - beat * 0.25));
        // A diamond goes out from the middle on every beat; the checker turns over on every bar.
        float front = abs(abs(c.x) + abs(c.y) - fract(beat) * 5.0);
        float diamond = smoothstep(0.45, 0.0, front) * (1.0 - fract(beat));
        float checker = mod(id.x + id.y + floor(bar), 2.0) * (0.12 + 0.5 * onBar());
        return inside * (0.06 + 0.15 * wave * wave + 0.8 * diamond + checker);
      }
      float hearts(vec2 p){
        vec2 cell = floor(p / 0.6), q = p - (cell + 0.25 + 0.5 * hash2(cell + 4.0)) * 0.6;
        float r = hash(cell + 8.3), small = 0.0;
        if (r >= 0.45) {
          float s = 0.1 + 0.08 * hash(cell + 2.2);
          float tw = 0.3 + 0.7 * pow(0.5 + 0.5 * sin(6.2832 * (beat * 0.25 + r * 5.0)), 2.0);
          small = smoothstep(0.012, -0.012, bigHeart(q, s)) * tw * 0.7;
        }
        // The big heart beats (lub-dub every two beats); another goes out from it on every bar.
        float t = fract(beat * 0.5) * 2.0;
        float hb = exp(-t * 6.0) + 0.7 * step(0.3, t) * exp(-(t - 0.3) * 6.0);
        float big = bigHeart(p, 2.6 * (1.0 + 0.035 * hb));
        float out1 = bigHeart(p, 2.6 + fract(bar) * 4.0);
        return small * smoothstep(0.0, 0.3, big) + line(big, 0.07) * (0.5 + 1.4 * hb) + step(big, 0.0) * 0.12 * hb
          + exp(-abs(big) / 0.3) * 0.15 * (0.3 + hb) + line(out1, 0.05) * (1.0 - fract(bar)) * 0.8;
      }
      float look(int k, vec2 p){
        return k == 1 ? stars(p) : k == 2 ? rings(p) : k == 3 ? tiles(p) : k == 4 ? hearts(p) : 0.0;
      }
      void main(){
        float reach = wipe * 6.0, d = length(vP);
        float v = d < reach ? look(kind, vP) : look(kindFrom, vP);
        if (wipe < 1.0) v += line(d - reach, 0.08) * (1.0 - wipe) * 2.0;
        float edge = smoothstep(0.0, 0.25, min(halfSize.x - abs(vP.x), halfSize.y - abs(vP.y)));
        gl_FragColor = vec4(color * level * v * edge * 1.2, 1.0);
      }`,
  });
}

// The starcloth: a black drape over the back wall with LEDs on it twinkling, not where the screen is. x and y in metres.
// Its small LEDs draw a big figure that runs out from the screen's middle with the song, by the floor's pattern: rays
// (stars, hearts), rings (rings), bands going up (tiles); and the whole cloth flashes a little on each bar.
function starclothMaterial(hole, reach) {
  return new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, blending: THREE.AdditiveBlending,
    uniforms: { color: { value: new THREE.Color(1, 1, 1) }, tint: { value: new THREE.Color(1, 1, 1) }, level: { value: 0 },
      beat: { value: 0 }, bar: { value: 0 }, time: { value: 0 }, kind: { value: 1 }, hole: { value: hole }, reach: { value: reach } },
    vertexShader: `varying vec2 vP; void main(){ vP = position.xy; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`,
    fragmentShader: `uniform vec3 color, tint; uniform float level, beat, bar, time, reach; uniform int kind; uniform vec4 hole; varying vec2 vP;
      ${HASH}
      ${ACCENTS}
      float figure(vec2 c){
        vec2 rel = c - hole.xy;
        float d = length(rel), a = atan(rel.y, rel.x);
        if (kind == 2) return exp(-fract(beat - d * 0.45) * 5.0);
        if (kind == 3) return exp(-fract(bar * 2.0 - c.y * 0.3) * 6.0) * step(0.4, mod(floor(c.x / 0.6) + floor(beat), 2.0));
        float ray = smoothstep(0.22, 0.0, abs(fract(a / 6.2832 * 20.0 + (kind == 4 ? beat * 0.05 : 0.0)) - 0.5));
        return ray * exp(-fract(beat * 0.5 - d * 0.25) * 5.0);
      }
      void main(){
        vec2 h = abs(vP - hole.xy) - hole.zw;
        if (max(h.x, h.y) < 0.05) discard;
        float sum = 0.0;
        for (int i = 0; i < 2; i++) {
          float size = i == 0 ? 0.2 : 0.5;
          vec2 cell = floor(vP / size), centre = (cell + 0.15 + 0.7 * hash2(cell + float(i) * 31.0)) * size, q = vP - centre;
          float r = hash(cell + 5.3 + float(i) * 11.0);
          float tw = pow(0.5 + 0.5 * sin(time * (1.2 + 2.5 * r) + r * 60.0), 6.0);
          float flash = i == 1 ? exp(-fract(beat + r) * 5.0) * step(0.7, r) : 0.0;
          float radius = i == 0 ? 0.028 : 0.045;
          float bright = 0.2 + 1.2 * tw + 1.5 * flash + (i == 0 ? 2.2 * figure(centre) : 0.0) + 0.5 * onBar();
          sum += exp(-dot(q, q) / (radius * radius)) * bright;
          // The big ones flare in a cross when they twinkle.
          if (i == 1) {
            vec2 d = abs(q);
            sum += (exp(-d.x / 0.004) * exp(-d.y / 0.12) + exp(-d.y / 0.004) * exp(-d.x / 0.12)) * (tw + flash) * 0.6;
          }
        }
        vec3 c = mix(color, tint, 0.4);
        // Past the stage's sides the cloth fades out: its ends stay dark, the stars round the dancers.
        float ends = smoothstep(reach + 1.5, reach - 0.5, abs(vP.x));
        gl_FragColor = vec4(c * sum * level * 0.35 * ends, 1.0);
      }`,
  });
}

/**
 * @param {THREE.Scene} scene
 * @param {THREE.WebGLRenderer} renderer
 * @param {THREE.Camera} camera
 * @param {{ background: THREE.Color, plain: THREE.Object3D[] }} page what the page shows without a stage (hidden on one)
 */
export function createStage(scene, renderer, camera, page) {
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  const group = new THREE.Group();
  scene.add(group);
  const composer = new EffectComposer(renderer);
  composer.addPass(new RenderPass(scene, camera));
  const bloom = new UnrealBloomPass(new THREE.Vector2(256, 256), 0.7, 0.5, 0.8);
  composer.addPass(bloom);
  composer.addPass(new OutputPass());
  const files = new Map();   // the screen's picture: file -> { texture } | { error }
  const unitGeometry = new THREE.CylinderGeometry(0.11, 0.14, 0.32, 16).rotateX(Math.PI / 2);   // its lens toward +z
  const lensGeometry = new THREE.CircleGeometry(0.1, 20).translate(0, 0, 0.165);
  const coneGeometry = new THREE.ConeGeometry(1, 1, 40, 1, true).translate(0, -0.5, 0);           // tip at the origin, down -y
  let data = null;
  let units = [];            // { data, light, body, lens, cone }
  let screen = null;         // { mesh, data }
  let leds = [];             // the floor's pattern, the deck's strip, the starcloth: { material, gain, starcloth? }
  let floorKinds = [];       // [seconds, kind] from the start: the floor's pattern and the cues that change it
  let shadowCount = 0;

  function clear() {
    for (const child of [...group.children]) {
      group.remove(child);
      child.traverse(o => {
        if (o.geometry && ![unitGeometry, lensGeometry, coneGeometry].includes(o.geometry)) o.geometry.dispose();
        if (o.material) [o.material].flat().forEach(m => m.dispose());
        if (o.isLight && o.shadow && o.shadow.map) o.shadow.map.dispose();
      });
    }
    units = [];
    screen = null;
    leds = [];
  }

  function plain(on) {
    for (const o of page.plain) o.visible = on;
    scene.background = on ? page.background : new THREE.Color(0x020205);
    renderer.toneMapping = on ? THREE.NoToneMapping : THREE.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 1;
  }

  const standard = (color, roughness, metalness = 0) => new THREE.MeshStandardMaterial({ color, roughness, metalness });

  function build(next) {
    data = next || null;
    clear();
    plain(!data);
    if (!data) return;
    const { width, depth, up, height } = data;

    // The deck: its top glossy (or matte) in its colour, its sides dark; the audience's floor and the back wall.
    const side = standard(0x0c0c10, 0.9);
    // A black floor showed no pool of light (the probe, DESIGN.md 8.3): every floor is lifted halfway to a mid grey.
    const top = standard(new THREE.Color(data.floor.colour).lerp(new THREE.Color(0x5a5a64), 0.5), data.floor.gloss ? 0.3 : 0.85, 0.1);
    const deck = new THREE.Mesh(new THREE.BoxGeometry(width, Math.max(up, 0.02), depth), [side, side, top, side, side, side]);
    deck.position.set(0, -Math.max(up, 0.02) / 2, 0);
    deck.receiveShadow = true;
    group.add(deck);
    const ground = new THREE.Mesh(new THREE.PlaneGeometry(80, 80), standard(0x050507, 1));
    ground.rotation.x = -Math.PI / 2;
    ground.position.y = -up - 0.001;
    ground.receiveShadow = true;
    group.add(ground);
    const wall = new THREE.Mesh(new THREE.PlaneGeometry(width + 6, height + up), standard(0x0e0e13, 0.92));
    wall.position.set(0, (height - up) / 2, -depth / 2);
    wall.receiveShadow = true;
    group.add(wall);
    group.add(new THREE.HemisphereLight(0x8090ff, 0x000000, 0.08));

    // The LED screen on the back wall: 16:9, as wide as it can be, its colour (times its picture) changing with the cues.
    if (data.screen) {
      const w = Math.min(width * 0.9, (height - 0.6) * 16 / 9), h = w * 9 / 16;
      const read = data.screen.file && files.get(data.screen.file);
      const material = new THREE.MeshBasicMaterial({ color: 0xffffff, map: read && read.texture ? read.texture : null });
      const mesh = new THREE.Mesh(new THREE.PlaneGeometry(w, h), material);
      mesh.position.set(0, 0.3 + h / 2, -depth / 2 + 0.01);
      group.add(mesh);
      screen = { mesh, data: data.screen };
    }

    // The LED surfaces. The floor's pattern lies just over the deck; with it, a strip along the deck's front.
    // The pattern from the start, then the cues' changes: [seconds, kind].
    floorKinds = [[-Infinity, PATTERN[data.floor.pattern] || 0], ...(data.floor.changes || []).map(([s, p]) => [s, PATTERN[p] || 0])];
    if (floorKinds.some(([, k]) => k)) {
      const material = patternMaterial(floorKinds[0][1], width, depth);
      const mesh = new THREE.Mesh(new THREE.PlaneGeometry(width, depth), material);
      mesh.rotation.x = -Math.PI / 2;   // plane x is world x, plane y is world -z
      mesh.position.y = 0.004;
      mesh.renderOrder = 1;
      group.add(mesh);
      leds.push({ material });
      for (const y of [-0.035, -Math.max(up, 0.1) + 0.035]) {
        const strip = new THREE.Mesh(new THREE.PlaneGeometry(width, 0.025), new THREE.MeshBasicMaterial({ color: 0x000000 }));
        strip.position.set(0, y, depth / 2 + 0.003);
        group.add(strip);
        leds.push({ material: strip.material, gain: 0.9 });
      }
    }
    if (data.starcloth) {
      const w = width + 6, h = height + up;
      const sw = data.screen ? Math.min(width * 0.9, (height - 0.6) * 16 / 9) : 0;
      const centreY = (height - up) / 2;
      const hole = data.screen ? new THREE.Vector4(0, 0.3 + sw * 9 / 32 - centreY, sw / 2, sw * 9 / 32) : new THREE.Vector4(0, 0, -1, -1);
      const material = starclothMaterial(hole, width / 2);
      material.uniforms.color.value.set(data.starcloth);
      const mesh = new THREE.Mesh(new THREE.PlaneGeometry(w, h), material);
      mesh.position.set(0, centreY, -depth / 2 + 0.005);
      group.add(mesh);
      leds.push({ material, starcloth: true });
    }

    for (const truss of data.trusses) {
      const bar = new THREE.Mesh(new THREE.BoxGeometry(truss.width, 0.3, 0.3), standard(0x3a3a40, 0.45, 0.8));
      bar.position.set(...truss.middle);
      group.add(bar);
    }

    // The fixtures: the followspot and the washes nearest the middle cast the shadows.
    const shadowed = new Set(data.fixtures
      .map((f, i) => ({ i, rank: (f.kind === 'followspot' ? 0 : f.kind === 'wash' || f.kind === 'spot' ? 1 : 2) * 100 + Math.abs(f.position[0]) }))
      .sort((a, b) => a.rank - b.rank).slice(0, SHADOWS).map(x => x.i));
    shadowCount = shadowed.size;
    data.fixtures.forEach((f, i) => {
      const light = new THREE.SpotLight(0xffffff, 0, 0, 0.3, PENUMBRA[f.kind] ?? 0.4, DECAY);
      light.position.set(...f.position);
      light.castShadow = shadowed.has(i);
      if (light.castShadow) {
        light.shadow.mapSize.set(1024, 1024);
        light.shadow.bias = -0.0005;
        light.shadow.camera.near = 0.5;
      }
      group.add(light, light.target);
      const body = new THREE.Mesh(unitGeometry, standard(0x16161a, 0.5, 0.6));
      body.position.set(...f.position);
      const lens = new THREE.Mesh(lensGeometry, new THREE.MeshBasicMaterial({ color: 0x000000 }));
      body.add(lens);
      group.add(body);
      const cone = new THREE.Mesh(coneGeometry, beamMaterial());
      cone.position.set(...f.position);
      cone.frustumCulled = false;
      group.add(cone);
      units.push({ data: f, light, body, lens, cone });
    });
    dress();
  }

  // Everything else in the scene (the dancers, the set) takes and casts the shadows of the lights.
  function dress() {
    if (!data) return;
    scene.traverse(o => {
      if (!o.isMesh || group === o.parent || o.material?.isShaderMaterial) return;
      if (units.some(u => u.cone === o || u.body === o || u.lens === o)) return;
      o.castShadow = true;
      o.receiveShadow = true;
    });
  }

  const aim = new THREE.Vector3(), from = new THREE.Vector3(), dir = new THREE.Vector3(), down = new THREE.Vector3(0, -1, 0);
  let posed = 0;
  /** Every fixture as Hanamichi worked it out at a frame of the clip (between two frames, the nearer). */
  function pose(frame) {
    if (!data) return;
    if (++posed % 30 === 1) dress();   // characters are read after the stage is built
    const halfW = data.width / 2, halfD = data.depth / 2;
    for (const u of units) {
      const frames = u.data.frames, count = frames.length / STRIDE;
      if (!count) continue;
      const k = Math.max(0, Math.min(count - 1, Math.round(frame))) * STRIDE;
      const level = frames[k], r = frames[k + 1], g = frames[k + 2], b = frames[k + 3];
      aim.set(frames[k + 4], frames[k + 5], frames[k + 6]);
      const half = frames[k + 7] * Math.PI / 360;
      from.copy(u.light.position);
      const distance = Math.max(0.5, from.distanceTo(aim));
      u.light.color.setRGB(r, g, b);
      u.light.angle = Math.min(Math.PI / 2 - 0.01, half);
      u.light.intensity = level * (u.data.brightness ?? 0.6) * Math.pow(distance, DECAY);
      u.light.target.position.copy(aim);
      u.light.visible = level > 0.001;
      u.body.lookAt(aim);
      u.lens.material.color.setRGB(r * level * 2.5, g * level * 2.5, b * level * 2.5);

      // The beam: from the lens to where it meets a floor (the stage's, or the audience's off it).
      dir.subVectors(aim, from).normalize();
      let length = distance * 1.3;
      if (dir.y < -0.02) {
        let t = from.y / -dir.y;
        const x = from.x + dir.x * t, z = from.z + dir.z * t;
        if (Math.abs(x) > halfW || Math.abs(z) > halfD) t = (from.y + data.up) / -dir.y;
        length = Math.min(t, 40);
      }
      const strength = data.haze * level * (BEAM_GAIN[u.data.kind] ?? 0.4);
      u.cone.visible = strength > 0.002;
      if (u.cone.visible) {
        const radius = Math.tan(half) * length;
        u.cone.scale.set(radius, length, radius);
        u.cone.quaternion.setFromUnitVectors(down, dir);
        u.cone.material.uniforms.color.value.setRGB(r, g, b);
        u.cone.material.uniforms.strength.value = strength;
      }
    }
    if (screen && screen.data.frames) {
      const frames = screen.data.frames, count = frames.length / 4;
      const k = Math.max(0, Math.min(count - 1, Math.round(frame))) * 4;
      // The colours are as written (`#101848` is that colour on the screen), dimmed by the level.
      screen.mesh.material.color.setRGB(frames[k + 1], frames[k + 2], frames[k + 3], THREE.SRGBColorSpace).multiplyScalar(frames[k] * SCREEN_GAIN);
    }
    if (leds.length) {
      // The LED surfaces on the screen's channel (its colour, level and pulse), or a steady white without a screen.
      let level = GLOW_ALONE;
      glow.setRGB(1, 1, 1);
      if (data.screen && data.screen.frames) {
        const frames = data.screen.frames, k = Math.max(0, Math.min(frames.length / 4 - 1, Math.round(frame))) * 4;
        level = frames[k];
        glow.setRGB(frames[k + 1], frames[k + 2], frames[k + 3], THREE.SRGBColorSpace);
      }
      const fps = data.fps || 30;
      const at = (list, f) => list && list.length ? list[Math.max(0, Math.min(list.length - 1, Math.round(f)))] : null;
      const beat = at(data.beats, frame) ?? frame / fps * 2;
      const bar = at(data.bars, frame) ?? beat / 4;
      const time = frame / fps;
      // The pattern now, and the one before it while the change wipes out from the middle (one beat).
      let now = 0;
      while (now + 1 < floorKinds.length && floorKinds[now + 1][0] <= time + 1e-6) now++;
      const kind = floorKinds.length ? floorKinds[now][1] : 0;
      const changed = now > 0 ? floorKinds[now][0] : -Infinity;
      const since = changed > -Infinity ? beat - (at(data.beats, changed * fps) ?? changed * 2) : Infinity;
      for (const led of leds) {
        const u = led.material.uniforms;
        if (!u) {
          led.material.color.copy(glow).multiplyScalar(level * (led.gain ?? 1));
          continue;
        }
        u.beat.value = beat;
        u.bar.value = bar;
        u.time.value = time;
        if (u.kindFrom) {
          u.kind.value = kind;
          u.kindFrom.value = now > 0 ? floorKinds[now - 1][1] : kind;
          u.wipe.value = Math.max(0, Math.min(1, since));
        } else if (led.starcloth) {
          u.kind.value = kind || 1;
        }
        if (led.starcloth) {
          // The starcloth keeps its own colour, a little of the screen's in it; it dims with the screen and is out in a blackout.
          u.tint.value.copy(glow);
          u.level.value = THREE.MathUtils.smoothstep(level, 0, 0.12) * (0.45 + 0.55 * Math.min(1, level));
        } else {
          u.color.value.copy(glow);
          u.level.value = level;
        }
      }
    }
  }
  const glow = new THREE.Color();

  /** The screen's picture, from the extension. */
  function setFile(file, bytes, error) {
    if (!data || !data.screen || data.screen.file !== file) {
      if (!/\.(png|jpe?g)$/i.test(file)) return;
    }
    if (error || !bytes) {
      files.set(file, { error: error || 'not read' });
      return;
    }
    const url = URL.createObjectURL(new Blob([bytes]));
    new THREE.TextureLoader().load(url, texture => {
      texture.colorSpace = THREE.SRGBColorSpace;
      files.set(file, { texture });
      URL.revokeObjectURL(url);
      if (screen && screen.data.file === file) {
        screen.mesh.material.map = texture;
        screen.mesh.material.needsUpdate = true;
      }
    }, undefined, () => { files.set(file, { error: 'the picture could not be read' }); URL.revokeObjectURL(url); });
  }

  /** The picture: through the bloom on a stage, else as the renderer draws it. */
  function render() {
    if (data) composer.render();
    else renderer.render(scene, camera);
  }

  function setSize(width, height) {
    composer.setPixelRatio(renderer.getPixelRatio());
    composer.setSize(width, height);
  }

  return { build, pose, setFile, render, setSize, dress, any: () => !!data, shadows: () => shadowCount };
}
