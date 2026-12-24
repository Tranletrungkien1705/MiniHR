// An office building at dusk with its front wall cut away. One floor per department, one desk lamp per person, a glass lift on the side.
// data: [{ label, value }]  people sitting on the floor follow value (up to 8 are drawn), the sign beside the floor has the true number.
import {
  BoxGeometry, CapsuleGeometry, Color, CylinderGeometry, Fog, Group, InstancedMesh, Mesh, MeshBasicMaterial, MeshPhysicalMaterial, MeshStandardMaterial, Object3D, PlaneGeometry, SphereGeometry,
} from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';
import { box, clamp, noise, normalsOf, paint, pixels, rnd } from './stage.js';

const N = 6; const H = 1.5; const W = 5.6; const D = 2.6; const DESKS = 8; const FACE = '"Plus Jakarta Sans Variable", "Be Vietnam Pro", sans-serif';
const flat = (l) => mergeGeometries(l.map((g) => (g.index ? g.toNonIndexed() : g))); const round = (w, h, d, r, x, y, z) => new RoundedBoxGeometry(w, h, d, 2, r).translate(x, y, z);

function planks() { const a = noise(256, 6, 4); return pixels(256, (i, x, y) => { const seam = x % 32 < 1 || (y + ((x / 32) | 0) * 90) % 128 < 1 ? 0.62 : 1; const k = (0.86 + a[i] * 0.26 + (((x / 32) | 0) * 37 % 10) * 0.012) * seam; return [186 * k, 142 * k, 98 * k]; }, { repeat: [3, 1.4] }); }
function sky() { // the city behind, just after sunset
  return paint(1024, 1024, (g, w, h) => {
    const s = g.createLinearGradient(0, 0, 0, h); s.addColorStop(0, '#16305e'); s.addColorStop(0.42, '#3f6bab'); s.addColorStop(0.68, '#a9b6d6'); s.addColorStop(0.8, '#f4c9a2'); s.addColorStop(0.9, '#e9a57e'); g.fillStyle = s; g.fillRect(0, 0, w, h);
    g.fillStyle = '#fff'; for (let i = 0; i < 90; i++) { g.globalAlpha = rnd() * 0.7; g.fillRect(rnd() * w, rnd() * h * 0.4, 1.6, 1.6); } g.globalAlpha = 1;
    for (let k = 0; k < 9; k++) { g.fillStyle = `rgba(255,214,186,${0.05 + rnd() * 0.12})`; g.beginPath(); g.ellipse(rnd() * w, h * (0.45 + rnd() * 0.3), 120 + rnd() * 170, 7 + rnd() * 12, 0, 0, 7); g.fill(); }
    for (const [tone, base, lift] of [['#7f8fbb', 0.8, 150], ['#53689c', 0.86, 180], ['#314777', 0.94, 210]]) for (let x = -20; x < w; x += 26 + rnd() * 44) { const bw = 26 + rnd() * 46; const bh = 40 + rnd() * lift; const y = h * base - bh + 60; g.fillStyle = tone; g.fillRect(x, y, bw, h); g.fillStyle = 'rgba(255,221,150,.75)'; for (let a = x + 5; a < x + bw - 5; a += 8) for (let b = y + 8; b < h * 0.97; b += 12) if (rnd() > 0.72) g.fillRect(a, b, 3, 5); }
  });
}

export function build({ scene, key, lamp, redraw }) {
  scene.fog = new Fog('#8ea3cb', 26, 60); scene.environmentIntensity = 0.42; key.color.set('#ffd9b8'); key.intensity = 1.35; key.position.set(-7, 12, 11); Object.assign(key.shadow.camera, { left: -7, right: 7, top: 11, bottom: -3 }); key.shadow.mapSize.set(2048, 2048);
  const mesh = (geo, mat, parent = scene, cast = true) => { const m = new Mesh(geo, mat); m.castShadow = cast; m.receiveShadow = true; parent.add(m); return m; };
  const grain = normalsOf(noise(256, 40, 3), 256, 1.6, { repeat: [3, 3] });
  const concrete = new MeshStandardMaterial({ color: '#e8edf6', roughness: 0.78, normalMap: grain }); const blue = new MeshStandardMaterial({ color: '#2971c6', roughness: 0.42, metalness: 0.3 }); const metal = new MeshStandardMaterial({ color: '#9fb0c8', roughness: 0.32, metalness: 0.8 }); const dark = new MeshStandardMaterial({ color: '#27324a', roughness: 0.55, metalness: 0.25 }); const oak = new MeshStandardMaterial({ map: planks(), roughness: 0.55 }); const leaf = new MeshStandardMaterial({ color: '#4d8a63', roughness: 0.9 });
  const glass = new MeshPhysicalMaterial({ color: '#cfe3ff', roughness: 0.05, transparent: true, opacity: 0.17, metalness: 0.1, depthWrite: false });
  mesh(new PlaneGeometry(34, 30).translate(0, 7, -9), new MeshBasicMaterial({ map: sky(), fog: false }), scene, false);

  // street level
  const wet = noise(256, 5, 5); mesh(new PlaneGeometry(40, 20).rotateX(-Math.PI / 2).translate(0, 0, 1), new MeshStandardMaterial({ map: pixels(256, (i) => { const k = 96 + wet[i] * 60; return [k * 0.92, k * 1.0, k * 1.2]; }, { repeat: [5, 3] }), roughness: 0.38, metalness: 0.15 }), scene, false);
  mesh(flat([round(W + 3.6, 0.24, D + 2.3, 0.06, 0.4, 0.12, 0.35)]), concrete); const shrubs = []; for (let i = 0; i < 26; i++) { const s = 0.16 + rnd() * 0.16; shrubs.push(new SphereGeometry(s, 10, 8).translate(-W / 2 - 0.9 + rnd() * 0.5, 0.3 + s * 0.5, -0.6 + rnd() * 2.2)); } mesh(flat(shrubs), leaf);
  mesh(flat([box(0.06, 1.9, 0.06, -3.1, 1.1, 1.9), box(0.36, 0.05, 0.12, -2.96, 2.06, 1.9)]), dark); for (const x of [-2.82]) { mesh(new SphereGeometry(0.055, 12, 8).translate(x, 2.0, 1.9), new MeshBasicMaterial({ color: '#ffeccb' }), scene, false); lamp(x, 2, 1.9, 1.7, '#ffd9a0'); lamp(x, 0.3, 2, 1.5, '#ffcf90').material.opacity = 0.35; }

  // floors
  const slab = flat([round(W + 0.24, 0.16, D + 0.2, 0.03, 0, 0, 0), box(0.18, H, D, -W / 2, H / 2, 0), box(0.18, H, D, W / 2, H / 2, 0)]); const deck = new PlaneGeometry(W - 0.18, D).rotateX(-Math.PI / 2).translate(0, 0.085, 0.02); const edge = box(W + 0.26, 0.05, 0.05, 0, 0.02, D / 2 + 0.11);
  const mull = []; for (let k = 0; k <= 6; k++) mull.push(box(0.05, H - 0.2, 0.07, -W / 2 + 0.18 + k * ((W - 0.36) / 6), H / 2, -D / 2 + 0.06)); mull.push(box(W - 0.2, 0.05, 0.07, 0, 0.5, -D / 2 + 0.06), box(W - 0.2, 0.06, 0.07, 0, H - 0.14, -D / 2 + 0.06)); const mullion = flat(mull);
  const rail = flat([box(W - 0.3, 0.03, 0.03, 0, 0.46, D / 2 - 0.05), ...Array.from({ length: 9 }, (_, k) => box(0.022, 0.38, 0.022, -W / 2 + 0.25 + k * ((W - 0.5) / 8), 0.27, D / 2 - 0.05))]);
  const tubes = flat([-1.75, 0, 1.75].flatMap((x) => [round(1.1, 0.035, 0.13, 0.015, x, H - 0.17, 0.25)])); const mats = Array.from({ length: N }, () => new MeshBasicMaterial({ color: '#fff3dc' }));
  const props = flat([box(0.5, 0.86, 0.3, -W / 2 + 0.42, 0.52, -D / 2 + 0.32), box(0.44, 0.02, 0.02, -W / 2 + 0.42, 0.66, -D / 2 + 0.48), box(0.44, 0.02, 0.02, -W / 2 + 0.42, 0.4, -D / 2 + 0.48), new CylinderGeometry(0.1, 0.08, 0.2, 14).translate(W / 2 - 0.36, 0.19, -D / 2 + 0.36)]); const plant = flat(Array.from({ length: 9 }, (_, k) => new SphereGeometry(0.1 + rnd() * 0.06, 8, 6).scale(1, 1.5, 1).translate(W / 2 - 0.36 + Math.cos(k * 2.4) * 0.12, 0.42 + (k % 3) * 0.13, -D / 2 + 0.36 + Math.sin(k * 2.4) * 0.12)));
  const hit = box(W + 3, H - 0.04, D + 0.3, 0.8, H / 2, 0); const hidden = new MeshBasicMaterial({ visible: false });
  const table = flat([round(0.52, 0.035, 0.42, 0.012, 0, 0.42, 0), box(0.03, 0.34, 0.36, -0.22, 0.25, 0), box(0.03, 0.34, 0.36, 0.22, 0.25, 0), box(0.03, 0.12, 0.03, 0, 0.49, -0.1), box(0.32, 0.015, 0.1, 0, 0.445, 0.06)]); const screen = round(0.36, 0.23, 0.025, 0.01, 0, 0.62, -0.1); const chair = flat([round(0.24, 0.05, 0.24, 0.02, 0, 0.3, 0.36), round(0.24, 0.3, 0.04, 0.02, 0, 0.47, 0.49), new CylinderGeometry(0.02, 0.02, 0.2, 8).translate(0, 0.2, 0.36), new CylinderGeometry(0.12, 0.12, 0.02, 14).translate(0, 0.1, 0.36)]);
  const torso = new CapsuleGeometry(0.095, 0.16, 4, 12).scale(1.12, 1, 0.8); const head = new SphereGeometry(0.075, 16, 12); const o = new Object3D(); const c = new Color(); const shirts = ['#2971c6', '#f0f4fa', '#e2a45b', '#5a6f98', '#c96f6f', '#7fb0a0', '#ffffff', '#3c4f78']; const skins = ['#e6b992', '#d79f78', '#f0c9a6'];
  const spot = (k) => [-2.0 + (k % 4) * 1.24 + (k > 3 ? 0.42 : 0), 0.085, k > 3 ? -0.55 : 0.45];
  const inst = (geo, mat, g, n = DESKS) => { const m = new InstancedMesh(geo, mat, n); m.castShadow = true; m.receiveShadow = true; g.add(m); return m; };
  const floors = Array.from({ length: N }, (_, i) => {
    const g = new Group(); g.userData.i = i; g.position.y = 0.3 + (N - 1 - i) * H; scene.add(g); mesh(slab, concrete, g); mesh(deck, oak, g, false); mesh(edge, blue, g, false); mesh(mullion, metal, g, false); mesh(rail, metal, g, false); mesh(tubes, mats[i], g, false); mesh(props, dark, g); mesh(plant, leaf, g); mesh(hit, hidden, g, false);
    const glow = mesh(new PlaneGeometry(W - 0.3, H - 0.25).translate(0, H / 2, -D / 2 + 0.02), new MeshBasicMaterial({ color: '#ffdf9e', transparent: true, opacity: 0.12, depthWrite: false }), g, false); const wash = lamp(0, H - 0.3, 0.3, 5, '#ffdfae', g); wash.scale.set(5.4, 1.5, 1);
    const desks = inst(table, new MeshStandardMaterial({ color: '#f4f6fa', roughness: 0.5 }), g); const screens = inst(screen, new MeshBasicMaterial(), g); screens.castShadow = false; const chairs = inst(chair, dark, g); const body = inst(torso, new MeshStandardMaterial({ roughness: 0.85 }), g); const heads = inst(head, new MeshStandardMaterial({ roughness: 0.65 }), g); const hair = inst(head, new MeshStandardMaterial({ color: '#2a2220', roughness: 0.95 }), g);
    for (let k = 0; k < DESKS; k++) { const [x, y, z] = spot(k); o.rotation.set(0, 0, 0); o.scale.setScalar(1); o.position.set(x, y - 0.0, z); o.updateMatrix(); desks.setMatrixAt(k, o.matrix); screens.setMatrixAt(k, o.matrix); chairs.setMatrixAt(k, o.matrix); body.setColorAt(k, c.set(shirts[(k * 3 + i) % 8])); heads.setColorAt(k, c.set(skins[(k + i) % 3])); }
    const print = paint(512, 288, () => {}); const plate = new Group(); plate.position.set(W / 2 + 1.98, H / 2, 0.75); g.add(plate); mesh(round(1.62, 0.96, 0.08, 0.04, 0, 0, 0), dark, plate); mesh(new PlaneGeometry(1.52, 0.86).translate(0, 0, 0.045), new MeshBasicMaterial({ map: print, toneMapped: false }), plate, false); mesh(flat([box(0.5, 0.04, 0.04, -1.04, 0, -0.1)]), metal, plate);
    return { g, print, plate, body, heads, hair, screens, glow, wash, pop: 0, n: -1, want: 0, phase: rnd() * 9 };
  });
  // roof and lift
  const roof = new Group(); scene.add(roof); mesh(flat([round(W + 0.3, 0.2, D + 0.24, 0.04, 0, 0, 0), box(W + 0.24, 0.26, 0.08, 0, 0.2, D / 2 + 0.06), box(0.08, 0.26, D, -W / 2, 0.2, 0), box(0.08, 0.26, D, W / 2, 0.2, 0)]), concrete, roof); mesh(flat([round(1.1, 0.5, 0.8, 0.05, 1.5, 0.35, -0.5), round(0.7, 0.36, 0.6, 0.04, 0.3, 0.28, -0.6), new CylinderGeometry(0.02, 0.03, 1.5, 8).translate(-1.9, 0.85, -0.6), new CylinderGeometry(0.2, 0.2, 0.05, 20).translate(1.3, 0.62, -0.5), new CylinderGeometry(0.2, 0.2, 0.05, 20).translate(1.75, 0.62, -0.5)]), metal, roof); const beacon = lamp(-1.9, 1.62, -0.6, 0.55, '#ff8b7a', roof); const hedge = []; for (let k = 0; k < 16; k++) hedge.push(new SphereGeometry(0.15 + rnd() * 0.06, 8, 6).translate(-2.4 + k * 0.17, 0.34, 0.9 + rnd() * 0.12)); mesh(flat(hedge), leaf, roof);
  const LX = W / 2 + 0.62; const shaft = mesh(new BoxGeometry(0.86, 1, 1.1), glass, scene, false); const rails = mesh(flat([box(0.05, 1, 0.05, -0.43, 0, 0.55), box(0.05, 1, 0.05, 0.43, 0, 0.55), box(0.05, 1, 0.05, -0.43, 0, -0.55), box(0.05, 1, 0.05, 0.43, 0, -0.55)]), metal);
  const cab = new Group(); scene.add(cab); mesh(flat([round(0.72, 0.06, 0.9, 0.02, 0, 0, 0), round(0.72, 0.06, 0.9, 0.02, 0, 1.08, 0), box(0.72, 1.05, 0.03, 0, 0.55, -0.43)]), blue, cab); mesh(new PlaneGeometry(0.6, 0.94).translate(0, 0.56, -0.4), new MeshBasicMaterial({ color: '#fff1d2' }), cab, false); lamp(0, 0.6, 0.35, 1.5, '#ffe2ae', cab).material.opacity = 0.5; const rider = mesh(torso.clone().scale(1.15, 1.7, 1.15).translate(0, 0.42, 0), new MeshStandardMaterial({ color: '#3c4f78', roughness: 0.8 }), cab); mesh(new SphereGeometry(0.085, 16, 12).translate(0, 0.78, 0), new MeshStandardMaterial({ color: '#e6b992', roughness: 0.6 }), rider, false); mesh(new CylinderGeometry(0.012, 0.012, 1, 6).translate(0, 1.6, 0), dark, cab, false);

  const write = (f, d) => { const g = f.print.image.getContext('2d'); g.fillStyle = '#10213f'; g.fillRect(0, 0, 512, 288); g.textAlign = 'left'; g.fillStyle = '#ffffff'; g.font = `600 158px ${FACE}`; g.fillText(d.value.toLocaleString('vi-VN'), 32, 144); g.fillStyle = '#b9d4fb'; g.font = `500 46px ${FACE}`; const lines = ['']; for (const w of d.label.split(' ')) { const next = `${lines[lines.length - 1]} ${w}`.trim(); if (g.measureText(next).width > 450 && lines[lines.length - 1]) lines.push(w); else lines[lines.length - 1] = next; } lines.slice(0, 2).forEach((l, i) => g.fillText(l, 34, (lines.length > 1 ? 210 : 232) + i * 52, 450)); f.print.needsUpdate = true; };
  let count = 0; let lift = 0.3; let goal = 0; let wait = 1;

  return {
    eye: [-5.2, 7.2, 20], look: [0.95, 5.2, 0], fov: 32, aspect: 0.72, sway: 1.7, hot: floors.map((f) => f.g),
    setData(list = []) {
      const rows = (list || []).slice(0, N); count = rows.length; floors.forEach((f, i) => { const d = rows[i]; f.g.visible = i < Math.max(1, count); f.g.position.y = 0.3 + (Math.max(1, count) - 1 - i) * H; f.plate.visible = Boolean(d); f.want = d ? Math.min(DESKS, d.value) : 0; f.n = -1; if (d) write(f, d); });
      const top = Math.max(1, count) * H; roof.position.y = 0.3 + top; shaft.scale.y = rails.scale.y = top + 0.2; shaft.position.set(LX, 0.3 + top / 2, 0); rails.position.copy(shaft.position);
    },
    update(t, dt, { open, mouse, live }) {
      const e = 1 - Math.pow(0.86, dt); const top = Math.max(1, count);
      floors.forEach((f, i) => { if (!f.g.visible) return; const on = open === i; f.pop += ((on ? 1 : 0) - f.pop) * e; const n = Math.min(f.want, Math.floor(clamp((t - 0.4 - i * 0.18) * 7, 0, f.want)));
        const lit = f.want ? 0.75 + Math.sin(t * 0.5 + f.phase) * 0.12 : 0.12; mats[i].color.set('#fff3dc').multiplyScalar(0.35 + lit * 0.7); f.glow.material.opacity = 0.05 + lit * 0.12 + f.pop * 0.2; f.wash.material.opacity = lit * 0.2 + f.pop * 0.3; f.plate.position.z = 0.75 + f.pop * 0.3; f.plate.scale.setScalar(1 + f.pop * 0.07);
        for (let k = 0; k < DESKS; k++) { const [x, y, z] = spot(k); const here = k < n ? 1 : 0.0001; const lean = Math.sin(t * 0.9 + k * 1.7 + f.phase) * 0.06; o.rotation.set(0.1 + lean * 0.5, 0, lean); o.scale.setScalar(here); o.position.set(x + lean * 0.1, y + 0.46, z + 0.33); o.updateMatrix(); f.body.setMatrixAt(k, o.matrix); o.position.set(x + lean * 0.25, y + 0.7, z + 0.31); o.rotation.set(0.1, lean * 5 + mouse.x * 0.4, 0); o.updateMatrix(); f.heads.setMatrixAt(k, o.matrix); o.position.y += 0.022; o.position.z += 0.02; o.scale.setScalar(here * 1.05); o.updateMatrix(); f.hair.setMatrixAt(k, o.matrix);
          const work = k < n ? 0.7 + 0.3 * Math.sin(t * (0.7 + (k % 3) * 0.4) + k * 2 + f.phase) : 0; f.screens.setColorAt(k, c.set('#1c2740').lerp(hue[(k + i) % 3], work)); }
        f.body.instanceMatrix.needsUpdate = f.heads.instanceMatrix.needsUpdate = f.hair.instanceMatrix.needsUpdate = f.screens.instanceColor.needsUpdate = true; });
      if (open >= 0 && open < top) goal = top - 1 - open; else if ((wait -= dt / 60) < 0) { wait = 3.2 + rnd() * 2; goal = Math.floor(rnd() * top); }
      lift += clamp((goal * H + 0.36 - lift) * 0.05, -0.034, 0.034) * dt * (live ? 1 : 0.7); cab.position.set(LX, lift, 0); beacon.material.opacity = 0.35 + Math.max(0, Math.sin(t * 2.1)) * 0.6; redraw();
    },
  };
}
const hue = [new Color('#bfe0ff'), new Color('#fff0cf'), new Color('#9ec9ff')];
