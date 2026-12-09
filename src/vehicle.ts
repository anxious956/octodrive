import { CAR_HALF_L, CAR_HALF_W, CITY, EXT, LANE_OFFSETS, roadPos, type Pose } from './config';
import { makeCar, type CarMesh } from './carModel';
import type { Box } from './city';
import type { Input } from './input';

const WHEELBASE = 2.9;
const MAX_FORWARD = 42;
const MAX_REVERSE = 8;
/** Right-hand lane of the third north-south road, just past an intersection. */
const START = { x: roadPos(2) - LANE_OFFSETS[0], z: roadPos(2) + 25, heading: 0 };

const clamp = (v: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, v));

/** Points around the car's outline, as [sideways, forward] offsets. */
const OUTLINE: [number, number][] = [
  [-CAR_HALF_W, -CAR_HALF_L],
  [CAR_HALF_W, -CAR_HALF_L],
  [-CAR_HALF_W, CAR_HALF_L],
  [CAR_HALF_W, CAR_HALF_L],
  [-CAR_HALF_W, 0],
  [CAR_HALF_W, 0],
  [0, -CAR_HALF_L],
  [0, CAR_HALF_L],
];

/** A steering angle (radians, left is positive) and an acceleration (m/s²). */
export interface DirectCommand {
  steerAngle: number;
  accel: number;
}

/** What drives the car this step: the keyboard, or a direct command from the autopilot or AI. */
export type Command = { keys: Input } | DirectCommand;

/** The car driven by the user, the autopilot or the AI. */
export class Ego implements Pose {
  x = START.x;
  z = START.z;
  heading = START.heading;
  v = 0;
  steer = 0;
  /** Acceleration applied in the last step, in m/s². */
  accel = 0;
  collisions = 0;
  /** Seconds left on the on-screen crash warning. */
  crashFlash = 0;
  /** Seconds since the last contact, so one crash is counted once. */
  private sinceHit = 10;
  mesh: CarMesh = makeCar(0xe9edf2);

  reset() {
    this.place(START.x, START.z, START.heading);
  }

  /** Puts the car somewhere else, for example at the start of a new run. */
  place(x: number, z: number, heading: number, v = 0) {
    Object.assign(this, { x, z, heading, v, steer: 0, accel: 0 });
    this.sync();
  }

  update(dt: number, cmd: Command, buildings: Box[], others: Pose[]) {
    const maxSteer = 0.6 / (1 + (Math.abs(this.v) / 14) ** 2);
    const rate = 1.8 * dt;
    const power = 5 * (1 - this.v / MAX_FORWARD);

    let a: number;
    let v: number;
    if ('keys' in cmd) {
      const input = cmd.keys;
      this.steer += clamp(input.steer * maxSteer - this.steer, -rate, rate);
      let stopAtZero = false;
      if (input.handbrake) {
        a = -Math.sign(this.v) * 12;
        stopAtZero = true;
      } else if (input.throttle) {
        a = this.v < -0.2 ? 9 : power;
      } else if (input.brake) {
        a = this.v > 0.2 ? -9.5 : this.v > -MAX_REVERSE ? -3 : 0;
      } else {
        a = -Math.sign(this.v) * (0.5 + 0.012 * this.v * this.v);
        stopAtZero = true;
      }
      v = this.v + a * dt;
      if (stopAtZero && v * this.v < 0) v = 0;
    } else {
      // Autopilot and AI give a steering angle and an acceleration. They never reverse.
      this.steer += clamp(clamp(cmd.steerAngle, -maxSteer, maxSteer) - this.steer, -rate, rate);
      a = clamp(cmd.accel, -9.5, power);
      v = Math.max(0, this.v + a * dt);
    }
    this.accel = a;
    this.v = v;

    const wasHitting = this.hits(buildings, others);
    const px = this.x;
    const pz = this.z;
    const ph = this.heading;
    this.heading += (this.v / WHEELBASE) * Math.tan(this.steer) * dt;
    this.x = clamp(this.x + Math.sin(this.heading) * this.v * dt, -EXT + 5, CITY + EXT - 5);
    this.z = clamp(this.z + Math.cos(this.heading) * this.v * dt, -EXT + 5, CITY + EXT - 5);

    // If something else drove into us, still let the car move away.
    if (!wasHitting && this.hits(buildings, others)) {
      this.x = px;
      this.z = pz;
      this.heading = ph;
      this.v *= -0.3;
      if (this.sinceHit > 1) {
        this.collisions++;
        this.crashFlash = 1.2;
      }
      this.sinceHit = 0;
    }
    this.sinceHit += dt;
    this.crashFlash = Math.max(0, this.crashFlash - dt);
    this.sync();
  }

  private hits(buildings: Box[], others: Pose[]) {
    const sin = Math.sin(this.heading);
    const cos = Math.cos(this.heading);
    for (const b of buildings) {
      if (b.minX - this.x > 4 || this.x - b.maxX > 4 || b.minZ - this.z > 4 || this.z - b.maxZ > 4) continue;
      for (const [side, fwd] of OUTLINE) {
        const x = this.x + fwd * sin - side * cos;
        const z = this.z + fwd * cos + side * sin;
        if (x > b.minX && x < b.maxX && z > b.minZ && z < b.maxZ) return true;
      }
    }
    // Each car is approximated by two circles, front and rear.
    for (const o of others) {
      const dx = o.x - this.x;
      const dz = o.z - this.z;
      if (dx * dx + dz * dz > 36) continue;
      const os = Math.sin(o.heading);
      const oc = Math.cos(o.heading);
      for (const f of [-1.2, 1.2]) {
        for (const g of [-1.2, 1.2]) {
          const ex = dx + g * os - f * sin;
          const ez = dz + g * oc - f * cos;
          if (ex * ex + ez * ez < 2.1 * 2.1) return true;
        }
      }
    }
    return false;
  }

  private sync() {
    this.mesh.position.set(this.x, 0, this.z);
    this.mesh.rotation.y = this.heading;
    for (const w of this.mesh.userData.frontWheels) w.rotation.y = this.steer;
  }
}
