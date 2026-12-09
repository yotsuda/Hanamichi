// The stage and its lights (Bamen M5, DESIGN.md 8.3, 8.4), as `bamen preview` writes them (`stage` in its JSON): the deck
// (its top the dancers' floor, y 0), the audience's floor below it, the dark back wall and its LED screen, the trusses and
// the fixtures. Bamen works out what every fixture gives at every frame (level, colour, the point it aims at, the beam's
// width); this page only shows it: a three.js SpotLight for each fixture (the main few cast shadows), its beam an additive
// cone the haze makes visible, its lens glowing, and the picture through ACES and a bloom. Without a stage the page is as
// before (render() is then the renderer's own).
import * as THREE from 'three';
import { EffectComposer } from 'three/examples/jsm/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/examples/jsm/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/examples/jsm/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/examples/jsm/postprocessing/OutputPass.js';

// From the MToon probe (DESIGN.md 8.3): a VRM is lit at about intensity / distance^decay. So each fixture's intensity is
// its level times its `brightness` (Bamen's, by kind: what it puts on what it is aimed at, 1 a face well lit) times its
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
  /** Every fixture as Bamen worked it out at a frame of the clip (between two frames, the nearer). */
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
  }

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
