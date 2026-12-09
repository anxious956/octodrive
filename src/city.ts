import * as THREE from 'three';
import { BLOCK, CITY, EXT, HALF, LANE_OFFSETS, N_ROADS, ROAD_W, STOP_DIST, roadPos, type Axis } from './config';
import { mulberry32 } from './rng';
import { lightState, type Light } from './signals';

/** A building's footprint on the ground. */
export interface Box {
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
}

export interface City {
  group: THREE.Group;
  buildings: Box[];
  /** Stretches of road between intersections, as [from, to] along the road. */
  segments: [number, number][];
  updateSignals(t: number): void;
}

/** Where dashed lane lines start in a segment, and how often they repeat. */
export const DASH = { lead: 1, length: 3, step: 9 };

const flat = new THREE.PlaneGeometry(1, 1).rotateX(-Math.PI / 2);

/** Collects flat painted rectangles and draws them all in one call. */
class Marks {
  private items: number[] = [];

  add(cx: number, cz: number, sx: number, sz: number) {
    this.items.push(cx, cz, sx, sz);
  }

  line(axis: Axis, r: number, offset: number, a: number, b: number, width: number) {
    if (axis === 'ns') this.add(r + offset, (a + b) / 2, width, b - a);
    else this.add((a + b) / 2, r + offset, b - a, width);
  }

  build(color: number) {
    const n = this.items.length / 4;
    const material = new THREE.MeshBasicMaterial({
      color,
      polygonOffset: true,
      polygonOffsetFactor: -2,
      polygonOffsetUnits: -2,
    });
    const mesh = new THREE.InstancedMesh(flat, material, n);
    const m = new THREE.Matrix4();
    for (let i = 0; i < n; i++) {
      const o = i * 4;
      m.makeScale(this.items[o + 2], 1, this.items[o + 3]);
      m.setPosition(this.items[o], 0.04, this.items[o + 1]);
      mesh.setMatrixAt(i, m);
    }
    mesh.instanceMatrix.needsUpdate = true;
    return mesh;
  }
}

function windowTexture() {
  const c = document.createElement('canvas');
  c.width = c.height = 128;
  const g = c.getContext('2d')!;
  g.fillStyle = '#ffffff';
  g.fillRect(0, 0, 128, 128);
  const rnd = mulberry32(7);
  for (let y = 0; y < 4; y++) {
    for (let x = 0; x < 4; x++) {
      g.fillStyle = `hsl(210, 26%, ${24 + rnd() * 22}%)`;
      g.fillRect(x * 32 + 6, y * 32 + 7, 20, 18);
    }
  }
  const tex = new THREE.CanvasTexture(c);
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 4;
  return tex;
}

const LAMP_ON: Record<Light, number> = { r: 0xff3b30, y: 0xffcc00, g: 0x30d158 };
const LAMP_OFF: Record<Light, number> = { r: 0x3a1512, y: 0x3a3010, g: 0x0f3a1c };
const LAMP_ORDER: Light[] = ['r', 'y', 'g'];

export function buildCity(): City {
  const group = new THREE.Group();
  const rnd = mulberry32(20261208);
  const buildings: Box[] = [];
  const span = CITY + 2 * EXT;
  const mid = CITY / 2;

  const ground = new THREE.Mesh(
    new THREE.PlaneGeometry(4000, 4000).rotateX(-Math.PI / 2),
    new THREE.MeshLambertMaterial({ color: 0x93a085 }),
  );
  ground.position.set(mid, 0, mid);
  ground.receiveShadow = true;
  group.add(ground);

  // Roads
  const asphalt = new THREE.MeshLambertMaterial({ color: 0x3f4349 });
  for (let k = 0; k < N_ROADS; k++) {
    const ns = new THREE.Mesh(flat, asphalt);
    ns.scale.set(ROAD_W, 1, span);
    ns.position.set(roadPos(k), 0.012, mid);
    const ew = new THREE.Mesh(flat, asphalt);
    ew.scale.set(span, 1, ROAD_W);
    ew.position.set(mid, 0.01, roadPos(k));
    ns.receiveShadow = ew.receiveShadow = true;
    group.add(ns, ew);
  }

  // Lane markings
  const margin = HALF + 4.5;
  const segments: [number, number][] = [[-EXT, roadPos(0) - margin]];
  for (let k = 0; k < N_ROADS - 1; k++) segments.push([roadPos(k) + margin, roadPos(k + 1) - margin]);
  segments.push([roadPos(N_ROADS - 1) + margin, CITY + EXT]);

  const white = new Marks();
  const yellow = new Marks();
  for (const axis of ['ns', 'ew'] as Axis[]) {
    for (let k = 0; k < N_ROADS; k++) {
      const r = roadPos(k);
      for (const [a, b] of segments) {
        white.line(axis, r, -(HALF - 0.25), a, b, 0.16);
        white.line(axis, r, HALF - 0.25, a, b, 0.16);
        yellow.line(axis, r, -0.16, a, b, 0.12);
        yellow.line(axis, r, 0.16, a, b, 0.12);
        for (let s = a + DASH.lead; s + DASH.length <= b; s += DASH.step) {
          white.line(axis, r, -3.5, s, s + DASH.length, 0.14);
          white.line(axis, r, 3.5, s, s + DASH.length, 0.14);
        }
      }
    }
  }

  // Crosswalks and stop lines
  const walk = HALF + 2.2;
  for (let i = 0; i < N_ROADS; i++) {
    for (let j = 0; j < N_ROADS; j++) {
      const x = roadPos(i);
      const z = roadPos(j);
      for (let o = -HALF + 1; o <= HALF - 1 + 1e-6; o += 1) {
        white.add(x + o, z - walk, 0.5, 2.8);
        white.add(x + o, z + walk, 0.5, 2.8);
        white.add(x - walk, z + o, 2.8, 0.5);
        white.add(x + walk, z + o, 2.8, 0.5);
      }
      white.add(x - HALF / 2, z - STOP_DIST, HALF - 0.4, 0.4);
      white.add(x + HALF / 2, z + STOP_DIST, HALF - 0.4, 0.4);
      white.add(x - STOP_DIST, z + HALF / 2, 0.4, HALF - 0.4);
      white.add(x + STOP_DIST, z - HALF / 2, 0.4, HALF - 0.4);
    }
  }
  group.add(white.build(0xe8e8e4), yellow.build(0xd9b23a));

  // Blocks: pavement, buildings and parks
  const tex = windowTexture();
  const sideMats = [0xd9d4cc, 0xc9ced6, 0xe4e1dc, 0xb8bfc7, 0xd6c8b8].map(
    (color) => new THREE.MeshLambertMaterial({ color, map: tex }),
  );
  const roofMat = new THREE.MeshLambertMaterial({ color: 0x6f747b });
  const pavement = new THREE.MeshLambertMaterial({ color: 0xb9bcc0 });
  const lawn = new THREE.MeshLambertMaterial({ color: 0x86a878 });
  const slabGeo = new THREE.BoxGeometry(1, 1, 1);
  const trees: [number, number, number][] = [];

  const addBuilding = (cx: number, cz: number, w: number, d: number, h: number) => {
    const geo = new THREE.BoxGeometry(w, h, d);
    const uv = geo.attributes.uv as THREE.BufferAttribute;
    const rows = Math.max(1, Math.round(h / 3.5)) / 4;
    for (let v = 0; v < 24; v++) {
      const face = Math.floor(v / 4);
      if (face === 2 || face === 3) continue;
      const cols = Math.max(1, Math.round((face < 2 ? d : w) / 4)) / 4;
      uv.setXY(v, uv.getX(v) * cols, uv.getY(v) * rows);
    }
    const side = sideMats[Math.floor(rnd() * sideMats.length)];
    const mesh = new THREE.Mesh(geo, [side, side, roofMat, roofMat, side, side]);
    mesh.position.set(cx, h / 2 + 0.16, cz);
    mesh.castShadow = mesh.receiveShadow = true;
    group.add(mesh);
    buildings.push({ minX: cx - w / 2, maxX: cx + w / 2, minZ: cz - d / 2, maxZ: cz + d / 2 });
  };

  for (let i = 0; i < N_ROADS - 1; i++) {
    for (let j = 0; j < N_ROADS - 1; j++) {
      const cx = roadPos(i) + HALF + BLOCK / 2;
      const cz = roadPos(j) + HALF + BLOCK / 2;
      const central = 1 - Math.min(1, Math.hypot(cx - mid, cz - mid) / (CITY * 0.6));
      const height = () => 9 + rnd() * 16 + central * rnd() * 60;

      const slab = new THREE.Mesh(slabGeo, pavement);
      slab.scale.set(BLOCK, 0.16, BLOCK);
      slab.position.set(cx, 0.08, cz);
      slab.receiveShadow = true;
      group.add(slab);

      const roll = rnd();
      if (roll < 0.14) {
        const grass = new THREE.Mesh(slabGeo, lawn);
        grass.scale.set(BLOCK - 8, 0.04, BLOCK - 8);
        grass.position.set(cx, 0.18, cz);
        grass.receiveShadow = true;
        group.add(grass);
        for (let n = 0; n < 16; n++) {
          trees.push([cx + (rnd() - 0.5) * (BLOCK - 14), cz + (rnd() - 0.5) * (BLOCK - 14), 0.8 + rnd() * 0.6]);
        }
      } else if (roll < 0.36) {
        const s = 40 + rnd() * 8;
        addBuilding(cx, cz, s, s, height() + 8);
      } else if (roll < 0.68) {
        const long = 46 + rnd() * 5;
        const short = 20 + rnd() * 3;
        if (rnd() < 0.5) {
          addBuilding(cx, cz - 13.5, long, short, height());
          addBuilding(cx, cz + 13.5, long, short, height());
        } else {
          addBuilding(cx - 13.5, cz, short, long, height());
          addBuilding(cx + 13.5, cz, short, long, height());
        }
      } else {
        for (const sx of [-1, 1]) {
          for (const sz of [-1, 1]) {
            addBuilding(cx + sx * 13.5, cz + sz * 13.5, 19 + rnd() * 4, 19 + rnd() * 4, height());
          }
        }
      }
    }
  }

  // Trees outside the city, kept clear of the roads
  for (let n = 0; n < 420; n++) {
    const x = -EXT + rnd() * span;
    const z = -EXT + rnd() * span;
    const scale = 0.8 + rnd() * 0.8;
    const outside = x < -12 || x > CITY + 12 || z < -12 || z > CITY + 12;
    let clear = outside;
    for (let k = 0; k < N_ROADS && clear; k++) {
      if (Math.abs(x - roadPos(k)) < HALF + 3 || Math.abs(z - roadPos(k)) < HALF + 3) clear = false;
    }
    if (clear) trees.push([x, z, scale]);
  }

  const trunks = new THREE.InstancedMesh(
    new THREE.CylinderGeometry(0.18, 0.24, 2.2, 6),
    new THREE.MeshLambertMaterial({ color: 0x6b5644 }),
    trees.length,
  );
  const crowns = new THREE.InstancedMesh(
    new THREE.IcosahedronGeometry(1.7, 0),
    new THREE.MeshLambertMaterial({ color: 0x5f8a56, flatShading: true }),
    trees.length,
  );
  const m = new THREE.Matrix4();
  trees.forEach(([x, z, s], n) => {
    m.makeScale(s, s, s).setPosition(x, 1.1 * s, z);
    trunks.setMatrixAt(n, m);
    m.makeScale(s, s * 1.15, s).setPosition(x, 3.4 * s, z);
    crowns.setMatrixAt(n, m);
  });
  trunks.castShadow = crowns.castShadow = true;
  group.add(trunks, crowns);

  // Traffic lights. Each approach has a post on the near-right corner, plus two large
  // heads over the lanes on the far side, where a waiting driver (and the camera) can see them.
  // Lamps are one-sided discs, so cross traffic's lights are not visible from the side.
  interface Signal {
    i: number;
    j: number;
    axis: Axis;
    last: Light | '';
    /** Index of this approach's first lamp; it has three sets of red, yellow, green. */
    base: number;
  }
  const SETS = 3;
  const signals: Signal[] = [];
  const poleAt: [number, number, number, number][] = []; // x, z, height, thickness
  const smallHeads: [number, number][] = [];
  const bigHeads: [number, number, number][] = []; // x, z, turn
  const arms: [number, number, number][] = []; // x, z, turn
  const lampAt: [number, number, number, number, number][] = []; // x, y, z, turn, radius

  const addLamps = (x: number, z: number, fx: number, fz: number, top: number, gap: number, radius: number, depth: number) => {
    const turn = Math.atan2(fx, fz);
    for (let row = 0; row < 3; row++) lampAt.push([x + fx * depth, top - row * gap, z + fz * depth, turn, radius]);
  };

  const c = HALF + 1;
  const far = HALF + 1.5;
  for (let i = 0; i < N_ROADS; i++) {
    for (let j = 0; j < N_ROADS; j++) {
      const x = roadPos(i);
      const z = roadPos(j);
      for (const axis of ['ns', 'ew'] as Axis[]) {
        for (const dir of [1, -1]) {
          const dx = axis === 'ns' ? 0 : dir;
          const dz = axis === 'ns' ? dir : 0;
          const rx = -dz; // the approaching driver's right-hand side
          const rz = dx;
          signals.push({ i, j, axis, last: '', base: lampAt.length });

          const px = x - dx * c + rx * c;
          const pz = z - dz * c + rz * c;
          poleAt.push([px, pz, 5.6, 1]);
          smallHeads.push([px, pz]);
          addLamps(px, pz, -dx, -dz, 5.4, 0.5, 0.19, 0.24);

          poleAt.push([x + dx * far + rx * c, z + dz * far + rz * c, 8, 1.7]);
          arms.push([x + dx * far + (rx * (c + 1)) / 2, z + dz * far + (rz * (c + 1)) / 2, Math.atan2(-rz, rx)]);
          for (const off of LANE_OFFSETS) {
            const hx = x + dx * far + rx * off;
            const hz = z + dz * far + rz * off;
            bigHeads.push([hx, hz, Math.atan2(-dx, -dz)]);
            addLamps(hx, hz, -dx, -dz, 7.15, 0.95, 0.42, 0.2);
          }
        }
      }
    }
  }

  const dark = new THREE.MeshLambertMaterial({ color: 0x24272b });
  const q = new THREE.Quaternion();
  const up = new THREE.Vector3(0, 1, 0);
  const at = new THREE.Vector3();
  const size = new THREE.Vector3();
  const instanced = (geo: THREE.BufferGeometry, material: THREE.Material, count: number) => {
    const mesh = new THREE.InstancedMesh(geo, material, count);
    group.add(mesh);
    return mesh;
  };

  const poles = instanced(new THREE.CylinderGeometry(0.09, 0.09, 1, 8), dark, poleAt.length);
  poleAt.forEach(([x, z, h, thick], n) => {
    poles.setMatrixAt(n, m.makeScale(thick, h, thick).setPosition(x, h / 2, z));
  });
  const posts = instanced(new THREE.BoxGeometry(0.46, 1.6, 0.46), dark, smallHeads.length);
  smallHeads.forEach(([x, z], n) => posts.setMatrixAt(n, m.makeTranslation(x, 4.9, z)));
  // Each large head has side plates in front of the lamps, like the visors on real signals,
  // so drivers on the cross street cannot read it from the side.
  const headParts = [
    new THREE.BoxGeometry(1.15, 3.1, 0.36),
    new THREE.BoxGeometry(0.06, 3.1, 0.75).translate(-0.6, 0, 0.55),
    new THREE.BoxGeometry(0.06, 3.1, 0.75).translate(0.6, 0, 0.55),
  ].map((geo) => instanced(geo, dark, bigHeads.length));
  bigHeads.forEach(([x, z, turn], n) => {
    m.compose(at.set(x, 6.2, z), q.setFromAxisAngle(up, turn), size.set(1, 1, 1));
    for (const part of headParts) part.setMatrixAt(n, m);
  });
  const beams = instanced(new THREE.BoxGeometry(HALF, 0.16, 0.16), dark, arms.length);
  arms.forEach(([x, z, turn], n) => {
    beams.setMatrixAt(n, m.compose(at.set(x, 7.85, z), q.setFromAxisAngle(up, turn), size.set(1, 1, 1)));
  });

  const lamps = instanced(new THREE.CircleGeometry(1, 18), new THREE.MeshBasicMaterial({ color: 0xffffff }), lampAt.length);
  const tint = new THREE.Color();
  lampAt.forEach(([x, y, z, turn, radius], n) => {
    lamps.setMatrixAt(n, m.compose(at.set(x, y, z), q.setFromAxisAngle(up, turn), size.set(radius, radius, 1)));
    lamps.setColorAt(n, tint.setHex(LAMP_OFF[LAMP_ORDER[n % 3]]));
  });

  const updateSignals = (t: number) => {
    let changed = false;
    for (const s of signals) {
      const state = lightState(s.i, s.j, s.axis, t);
      if (state === s.last) continue;
      s.last = state;
      changed = true;
      for (let n = 0; n < SETS * 3; n++) {
        const lamp = LAMP_ORDER[n % 3];
        lamps.setColorAt(s.base + n, tint.setHex(lamp === state ? LAMP_ON[lamp] : LAMP_OFF[lamp]));
      }
    }
    if (changed && lamps.instanceColor) lamps.instanceColor.needsUpdate = true;
  };
  updateSignals(0);

  return { group, buildings, segments, updateSignals };
}
