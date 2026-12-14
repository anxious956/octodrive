import { CAR_HALF_L, HALF, LANE_OFFSETS, N_ROADS, STOP_DIST, roadPos, type Axis, type Pose } from './config';
import { lightState } from './signals';
import { HI, LO, follow, type Npc } from './traffic';
import type { DirectCommand } from './vehicle';

/** One lane of one road, in one direction. The autopilot follows it straight through the city. */
export interface Route {
  axis: Axis;
  road: number;
  dir: 1 | -1;
  lane: number;
}

export const CRUISE_SPEED = 11; // m/s, about 40 km/h
const WHEELBASE = 2.9;

const clamp = (v: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, v));

/** Sideways position of the lane's centre line (x for 'ns' roads, z for 'ew' roads). */
export function laneCentre(r: Route) {
  const off = LANE_OFFSETS[r.lane];
  return r.axis === 'ns' ? roadPos(r.road) - r.dir * off : roadPos(r.road) + r.dir * off;
}

/** Position along the route's road. */
export const along = (r: Route, p: { x: number; z: number }) => (r.axis === 'ns' ? p.z : p.x);
/** Position across the route's road. */
export const across = (r: Route, p: { x: number; z: number }) => (r.axis === 'ns' ? p.x : p.z);

export function routeHeading(r: Route) {
  if (r.axis === 'ns') return r.dir > 0 ? 0 : Math.PI;
  return r.dir > 0 ? Math.PI / 2 : -Math.PI / 2;
}

/** How far the car is from the lane's centre, in metres. Left of centre is positive. */
export function lateralError(r: Route, p: Pose) {
  const side = across(r, p) - laneCentre(r);
  // On an 'ns' road heading +Z, left is +X. On an 'ew' road heading +X, left is -Z.
  return r.axis === 'ns' ? side * r.dir : -side * r.dir;
}

/** A point on the lane, optionally shifted sideways (left is positive). */
export function routePoint(r: Route, s: number, left = 0) {
  const c = laneCentre(r) + (r.axis === 'ns' ? left * r.dir : -left * r.dir);
  return r.axis === 'ns' ? { x: c, z: s } : { x: s, z: c };
}

/** The lane the car is in, judged from where it is and which way it faces. */
export function nearestRoute(p: Pose): Route | null {
  const fx = Math.sin(p.heading);
  const fz = Math.cos(p.heading);
  const axis: Axis = Math.abs(fz) >= Math.abs(fx) ? 'ns' : 'ew';
  const dir = (axis === 'ns' ? fz : fx) >= 0 ? 1 : -1;
  let best: Route | null = null;
  let bestGap = HALF + 2;
  for (let road = 0; road < N_ROADS; road++) {
    for (let lane = 0; lane < LANE_OFFSETS.length; lane++) {
      const r: Route = { axis, road, dir, lane };
      const gap = Math.abs(across(r, p) - laneCentre(r));
      if (gap < bestGap) {
        bestGap = gap;
        best = r;
      }
    }
  }
  return best;
}

/** True once the car has driven off the far end of its road. */
export function pastEnd(r: Route, p: Pose) {
  const s = along(r, p);
  return r.dir > 0 ? s > HI : s < LO;
}

/** Distance from the front bumper to the next stop line, and which crossing it belongs to. */
export function nextStop(r: Route, s: number) {
  let dist = Infinity;
  let cross = -1;
  for (let k = 0; k < N_ROADS; k++) {
    const d = (roadPos(k) - r.dir * STOP_DIST - s) * r.dir - CAR_HALF_L;
    if (d > -0.3 && d < dist) {
      dist = d;
      cross = k;
    }
  }
  return { dist, cross };
}

const STOP_MARGIN = 1.5; // m: stop this far before the line
const START_BRAKING = 1.2; // m/s2: begin braking once a steady brake this firm is needed
const YELLOW_STOP_DECEL = 3; // m/s2: at yellow, stop only if this brake (or less) is enough
const MAX_BRAKE = 6;

/**
 * Braking for a stop line: one steady deceleration that ends exactly at the line, instead of a
 * gentle start and a hard finish. `need` is that deceleration; `accel` is the command.
 */
export function stopBrake(v: number, dist: number) {
  const room = dist - STOP_MARGIN;
  if (v < 0.3 && room < 1.5) return { need: 0, accel: -2 }; // standing at the line: hold
  if (room <= 0.05) return { need: v > 1 ? Infinity : 0, accel: v > 1 ? -MAX_BRAKE : -3 };
  const need = (v * v) / (2 * room);
  if (need < START_BRAKING) return { need, accel: Infinity };
  return { need, accel: -Math.min(need, MAX_BRAKE) };
}

/**
 * The rule-based driver. It reads exact positions from the simulator, keeps the lane,
 * follows the car ahead and stops at red lights. The AI learns by copying it.
 */
export function expert(p: Pose, r: Route, npcs: Npc[], t: number): DirectCommand {
  const v = Math.max(0, p.v);
  const s = along(r, p);

  // Steering: aim at a point further down the lane (pure pursuit).
  const reach = clamp(5 + 0.7 * v, 6, 16);
  const target = routePoint(r, s + r.dir * reach);
  const dx = target.x - p.x;
  const dz = target.z - p.z;
  const sin = Math.sin(p.heading);
  const cos = Math.cos(p.heading);
  const ahead = dx * sin + dz * cos;
  const left = dx * cos - dz * sin;
  const steerAngle = Math.atan((2 * WHEELBASE * Math.sin(Math.atan2(left, ahead))) / reach);

  // Speed: cruise, unless a car or a red light is ahead.
  let accel = follow(v, CRUISE_SPEED, Infinity, 0);
  const centre = laneCentre(r);
  for (const n of npcs) {
    const gap = (along(r, n) - s) * r.dir;
    if (gap <= 0 || gap > 80 || Math.abs(across(r, n) - centre) > 1.9) continue;
    const theirSpeed = n.axis === r.axis && n.dir === r.dir ? n.v : 0;
    accel = Math.min(accel, follow(v, CRUISE_SPEED, gap - 2 * CAR_HALF_L, v - theirSpeed));
  }
  const stop = nextStop(r, s);
  if (stop.cross >= 0 && stop.dist < 90) {
    const state = r.axis === 'ns' ? lightState(r.road, stop.cross, 'ns', t) : lightState(stop.cross, r.road, 'ew', t);
    const brake = stopBrake(v, stop.dist);
    // Red: always stop. Yellow: stop only if a firm but normal brake is enough, otherwise drive on.
    // The choice depends only on speed and distance, which the camera can see, so the AI can
    // learn one clear answer instead of averaging "stop hard" and "keep going" into a weak brake.
    if (state === 'r' || (state === 'y' && brake.need <= YELLOW_STOP_DECEL)) accel = Math.min(accel, brake.accel);
  }

  return { steerAngle: clamp(steerAngle, -0.5, 0.5), accel: clamp(accel, -6, 2.5) };
}
