import * as THREE from 'three';
import { CAR_HALF_L, CITY, EXT, HALF, LANE_OFFSETS, N_ROADS, STOP_DIST, roadPos, type Axis, type Pose } from './config';
import { makeCar } from './carModel';
import { lightState, type Light } from './signals';

export interface Npc extends Pose {
  axis: Axis;
  road: number;
  dir: 1 | -1;
  lane: number;
  /** Position along the road. */
  s: number;
  vmax: number;
  mesh: THREE.Group;
}

// Car-following model (IDM): comfortable acceleration, braking, time gap, standstill gap.
const ACCEL = 2.2;
const DECEL = 3;
const TIME_GAP = 1.3;
const MIN_GAP = 2.5;

/** Acceleration that keeps a safe gap to something `gap` metres ahead. */
export function follow(v: number, vmax: number, gap: number, closing: number) {
  const free = 1 - (v / vmax) ** 4;
  if (gap === Infinity) return ACCEL * free;
  const wanted = MIN_GAP + Math.max(0, v * TIME_GAP + (v * closing) / (2 * Math.sqrt(ACCEL * DECEL)));
  return ACCEL * (free - (wanted / Math.max(gap, 0.1)) ** 2);
}

const PAINTS = [0x3a6ea5, 0xa33b3b, 0x4a4f57, 0xc9c9c4, 0x2f7d5b, 0xc28a2c, 0x1f2326, 0x7a5fa0];
/** Cars drive between these two points along a road, then wrap around. */
export const LO = -EXT + 10;
export const HI = CITY + EXT - 10;

/** Other cars: they keep their lane, follow the car ahead and obey the lights. */
export class Traffic {
  npcs: Npc[] = [];

  constructor(scene: THREE.Object3D, rnd: () => number, perDirection: number, avoid: Pose) {
    for (const axis of ['ns', 'ew'] as Axis[]) {
      for (let road = 0; road < N_ROADS; road++) {
        for (const dir of [1, -1] as const) {
          for (let n = 0; n < perDirection; n++) this.spawn(scene, rnd, axis, road, dir, avoid);
        }
      }
    }
  }

  private spawn(scene: THREE.Object3D, rnd: () => number, axis: Axis, road: number, dir: 1 | -1, avoid: Pose) {
    for (let attempt = 0; attempt < 40; attempt++) {
      const lane = rnd() < 0.5 ? 0 : 1;
      const s = LO + 10 + rnd() * (HI - LO - 20);
      let free = true;
      for (let k = 0; k < N_ROADS && free; k++) {
        if (Math.abs(s - roadPos(k)) < STOP_DIST + 4) free = false;
      }
      for (const o of this.npcs) {
        if (o.axis === axis && o.road === road && o.dir === dir && o.lane === lane && Math.abs(o.s - s) < 16) {
          free = false;
        }
      }
      if (!free) continue;
      const npc: Npc = {
        axis, road, dir, lane, s,
        x: 0, z: 0, heading: 0,
        v: 0,
        vmax: 8 + rnd() * 5,
        mesh: makeCar(PAINTS[Math.floor(rnd() * PAINTS.length)]),
      };
      this.place(npc);
      if (Math.hypot(npc.x - avoid.x, npc.z - avoid.z) < 30) continue;
      npc.v = npc.vmax * 0.7;
      scene.add(npc.mesh);
      this.npcs.push(npc);
      return;
    }
  }

  private place(n: Npc) {
    const r = roadPos(n.road);
    const off = LANE_OFFSETS[n.lane];
    if (n.axis === 'ns') {
      n.x = r - n.dir * off;
      n.z = n.s;
      n.heading = n.dir > 0 ? 0 : Math.PI;
    } else {
      n.x = n.s;
      n.z = r + n.dir * off;
      n.heading = n.dir > 0 ? Math.PI / 2 : -Math.PI / 2;
    }
    n.mesh.position.set(n.x, 0, n.z);
    n.mesh.rotation.y = n.heading;
  }

  update(dt: number, t: number, ego: Pose) {
    for (const n of this.npcs) {
      let acc = follow(n.v, n.vmax, Infinity, 0);

      // The car ahead in the same lane.
      for (const o of this.npcs) {
        if (o === n || o.axis !== n.axis || o.road !== n.road || o.dir !== n.dir || o.lane !== n.lane) continue;
        const ahead = (o.s - n.s) * n.dir;
        if (ahead > 0 && ahead < 80) {
          acc = Math.min(acc, follow(n.v, n.vmax, ahead - 2 * CAR_HALF_L, n.v - o.v));
        }
      }

      // The user's car, if it is in this car's path.
      const sin = Math.sin(n.heading);
      const cos = Math.cos(n.heading);
      const dx = ego.x - n.x;
      const dz = ego.z - n.z;
      const ahead = dx * sin + dz * cos;
      const side = -dx * cos + dz * sin;
      if (ahead > 0 && ahead < 45 && Math.abs(side) < 2.1) {
        const egoSpeed = Math.max(0, ego.v * Math.cos(ego.heading - n.heading));
        acc = Math.min(acc, follow(n.v, n.vmax, ahead - 2 * CAR_HALF_L, n.v - egoSpeed));
      }

      // The next traffic light.
      let dist = Infinity;
      let cross = -1;
      for (let k = 0; k < N_ROADS; k++) {
        const d = (roadPos(k) - n.dir * STOP_DIST - n.s) * n.dir - CAR_HALF_L;
        if (d > -0.3 && d < dist) {
          dist = d;
          cross = k;
        }
      }
      if (cross >= 0 && dist < 70) {
        const state = n.axis === 'ns' ? lightState(n.road, cross, 'ns', t) : lightState(cross, n.road, 'ew', t);
        const canStop = dist > (n.v * n.v) / 7;
        if (state === 'r' || (state === 'y' && canStop)) {
          acc = Math.min(acc, follow(n.v, n.vmax, dist + 1.5, n.v));
        }
      }

      n.v = Math.max(0, n.v + Math.max(-9, acc) * dt);
      n.s += n.dir * n.v * dt;
      if (n.dir > 0 && n.s > HI) n.s = LO;
      if (n.dir < 0 && n.s < LO) n.s = HI;
      this.place(n);
    }
  }
}

export interface SignalAhead {
  /** Identifies the approach, so each red light is only counted once. */
  key: string;
  /** Metres from the front bumper to the stop line (negative once past it). */
  dist: number;
  state: Light;
}

/** The traffic light the car is driving towards, if it is on a road and roughly aligned with it. */
export function signalAhead(p: Pose, t: number): SignalAhead | null {
  const fx = Math.sin(p.heading);
  const fz = Math.cos(p.heading);
  let axis: Axis;
  let dir: number;
  let lateral: number;
  let s: number;
  if (Math.abs(fz) > 0.82) {
    axis = 'ns';
    dir = Math.sign(fz);
    lateral = p.x;
    s = p.z;
  } else if (Math.abs(fx) > 0.82) {
    axis = 'ew';
    dir = Math.sign(fx);
    lateral = p.z;
    s = p.x;
  } else {
    return null;
  }

  let road = -1;
  for (let k = 0; k < N_ROADS; k++) if (Math.abs(lateral - roadPos(k)) < HALF) road = k;
  if (road < 0) return null;

  let dist = Infinity;
  let cross = -1;
  for (let k = 0; k < N_ROADS; k++) {
    const d = (roadPos(k) - dir * STOP_DIST - s) * dir - CAR_HALF_L;
    if (d > -2 && d < dist) {
      dist = d;
      cross = k;
    }
  }
  if (cross < 0 || dist > 150) return null;
  const state = axis === 'ns' ? lightState(road, cross, 'ns', t) : lightState(cross, road, 'ew', t);
  return { key: `${axis}${road}:${cross}:${dir}`, dist, state };
}
