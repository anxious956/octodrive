import { CAR_HALF_L, CAR_HALF_W, type Pose } from './config';
import type { Box } from './city';

export const RAYS = 120;
export const RANGE = 70;

export const HIT_NONE = 0;
export const HIT_BUILDING = 1;
export const HIT_VEHICLE = 2;

/** One sweep of the distance sensor. Ray 0 points forward; rays go round to the left. */
export interface Scan {
  dist: Float32Array;
  kind: Uint8Array;
}

export const newScan = (): Scan => ({ dist: new Float32Array(RAYS), kind: new Uint8Array(RAYS) });

/** Distance along a ray to a rectangle, or Infinity if it misses. */
function rayBox(
  ox: number, oz: number, dx: number, dz: number,
  minX: number, maxX: number, minZ: number, maxZ: number,
) {
  let t0 = 0;
  let t1 = Infinity;
  if (Math.abs(dx) < 1e-9) {
    if (ox < minX || ox > maxX) return Infinity;
  } else {
    const a = (minX - ox) / dx;
    const b = (maxX - ox) / dx;
    t0 = Math.max(t0, Math.min(a, b));
    t1 = Math.min(t1, Math.max(a, b));
    if (t0 > t1) return Infinity;
  }
  if (Math.abs(dz) < 1e-9) {
    if (oz < minZ || oz > maxZ) return Infinity;
  } else {
    const a = (minZ - oz) / dz;
    const b = (maxZ - oz) / dz;
    t0 = Math.max(t0, Math.min(a, b));
    t1 = Math.min(t1, Math.max(a, b));
    if (t0 > t1) return Infinity;
  }
  return t0;
}

const nearBoxes: Box[] = [];
const nearCars: Pose[] = [];

function gather(ego: Pose, buildings: Box[], cars: Pose[]) {
  nearBoxes.length = 0;
  nearCars.length = 0;
  for (const b of buildings) {
    if (b.minX - ego.x > RANGE || ego.x - b.maxX > RANGE || b.minZ - ego.z > RANGE || ego.z - b.maxZ > RANGE) continue;
    nearBoxes.push(b);
  }
  for (const c of cars) {
    if (Math.hypot(c.x - ego.x, c.z - ego.z) < RANGE + 3) nearCars.push(c);
  }
}

/** Sweeps the distance sensor around the car. */
export function scan(ego: Pose, buildings: Box[], cars: Pose[], out: Scan) {
  gather(ego, buildings, cars);
  for (let k = 0; k < RAYS; k++) {
    const angle = ego.heading + (k * 2 * Math.PI) / RAYS;
    const dx = Math.sin(angle);
    const dz = Math.cos(angle);
    let best = RANGE;
    let kind = HIT_NONE;
    for (const b of nearBoxes) {
      const t = rayBox(ego.x, ego.z, dx, dz, b.minX, b.maxX, b.minZ, b.maxZ);
      if (t < best) {
        best = t;
        kind = HIT_BUILDING;
      }
    }
    for (const c of nearCars) {
      // Work in the other car's own frame, where it is an upright rectangle.
      const sin = Math.sin(c.heading);
      const cos = Math.cos(c.heading);
      const rx = ego.x - c.x;
      const rz = ego.z - c.z;
      const t = rayBox(
        rx * cos - rz * sin, rx * sin + rz * cos,
        dx * cos - dz * sin, dx * sin + dz * cos,
        -CAR_HALF_W, CAR_HALF_W, -CAR_HALF_L, CAR_HALF_L,
      );
      if (t < best) {
        best = t;
        kind = HIT_VEHICLE;
      }
    }
    out.dist[k] = best;
    out.kind[k] = kind;
  }
}

/** Cars within range that are not hidden behind a building. Call after `scan`. */
export function visibleCars<T extends Pose>(ego: Pose, cars: T[], maxDist = 65): T[] {
  const seen: T[] = [];
  for (const c of cars) {
    const dx = c.x - ego.x;
    const dz = c.z - ego.z;
    const d = Math.hypot(dx, dz);
    if (d > maxDist || d < 0.1) continue;
    let hidden = false;
    for (const b of nearBoxes) {
      if (rayBox(ego.x, ego.z, dx / d, dz / d, b.minX, b.maxX, b.minZ, b.maxZ) < d) {
        hidden = true;
        break;
      }
    }
    if (!hidden) seen.push(c);
  }
  return seen;
}
