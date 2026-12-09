import { CAR_HALF_L, CAR_HALF_W, CITY, EXT, HALF, N_ROADS, STOP_DIST, roadPos, type Axis, type Pose } from './config';
import { DASH } from './city';
import { HIT_BUILDING, RANGE, RAYS, type Scan } from './sensors';
import { lightState, type Light } from './signals';

const LIGHT_COLOR: Record<Light, string> = { r: '#ff453a', y: '#ffd60a', g: '#32d74b' };
const SCALE = 3.2; // pixels per metre
const REACH = 130; // metres of map drawn around the car

/** Top-down drawing of what the car's sensors have picked up, with the car facing up. */
export class PerceptionView {
  private g: CanvasRenderingContext2D;
  private w: number;
  private h: number;

  constructor(canvas: HTMLCanvasElement, private segments: [number, number][]) {
    const dpr = Math.min(devicePixelRatio, 2);
    this.w = canvas.clientWidth;
    this.h = canvas.clientHeight;
    canvas.width = this.w * dpr;
    canvas.height = this.h * dpr;
    this.g = canvas.getContext('2d')!;
    this.g.scale(dpr, dpr);
  }

  draw(ego: Pose, scan: Scan, cars: Pose[], t: number) {
    const g = this.g;
    const cx = this.w / 2;
    const cy = this.h * 0.72;
    const sin = Math.sin(ego.heading);
    const cos = Math.cos(ego.heading);
    const X = (x: number, z: number) => cx + (-(x - ego.x) * cos + (z - ego.z) * sin) * SCALE;
    const Y = (x: number, z: number) => cy - ((x - ego.x) * sin + (z - ego.z) * cos) * SCALE;

    const quad = (x0: number, z0: number, x1: number, z1: number, fill: string) => {
      g.fillStyle = fill;
      g.beginPath();
      g.moveTo(X(x0, z0), Y(x0, z0));
      g.lineTo(X(x1, z0), Y(x1, z0));
      g.lineTo(X(x1, z1), Y(x1, z1));
      g.lineTo(X(x0, z1), Y(x0, z1));
      g.fill();
    };
    const seg = (x0: number, z0: number, x1: number, z1: number, color: string, width: number) => {
      g.strokeStyle = color;
      g.lineWidth = width;
      g.beginPath();
      g.moveTo(X(x0, z0), Y(x0, z0));
      g.lineTo(X(x1, z1), Y(x1, z1));
      g.stroke();
    };
    const along = (axis: Axis, r: number, off: number, a: number, b: number, color: string, width: number) => {
      if (axis === 'ns') seg(r + off, a, r + off, b, color, width);
      else seg(a, r + off, b, r + off, color, width);
    };

    g.fillStyle = '#0d1117';
    g.fillRect(0, 0, this.w, this.h);

    // Road surface
    const lo = -EXT;
    const hi = CITY + EXT;
    for (let k = 0; k < N_ROADS; k++) {
      const r = roadPos(k);
      if (Math.abs(r - ego.x) < REACH) {
        quad(r - HALF, Math.max(lo, ego.z - REACH), r + HALF, Math.min(hi, ego.z + REACH), '#1b212b');
      }
      if (Math.abs(r - ego.z) < REACH) {
        quad(Math.max(lo, ego.x - REACH), r - HALF, Math.min(hi, ego.x + REACH), r + HALF, '#1b212b');
      }
    }

    // Lane lines
    for (const axis of ['ns', 'ew'] as Axis[]) {
      const across = axis === 'ns' ? ego.x : ego.z;
      const p = axis === 'ns' ? ego.z : ego.x;
      for (let k = 0; k < N_ROADS; k++) {
        const r = roadPos(k);
        if (Math.abs(r - across) > REACH) continue;
        for (const [a, b] of this.segments) {
          const a2 = Math.max(a, p - REACH);
          const b2 = Math.min(b, p + REACH);
          if (a2 >= b2) continue;
          along(axis, r, -HALF, a2, b2, '#465061', 1.2);
          along(axis, r, HALF, a2, b2, '#465061', 1.2);
          along(axis, r, 0, a2, b2, '#7a6a2c', 1.4);
          for (let s = a + DASH.lead; s + DASH.length <= b; s += DASH.step) {
            if (s + DASH.length < p - REACH || s > p + REACH) continue;
            along(axis, r, -3.5, s, s + DASH.length, '#3b4554', 1);
            along(axis, r, 3.5, s, s + DASH.length, '#3b4554', 1);
          }
        }
      }
    }

    // Traffic lights, drawn as coloured stop lines
    for (let i = 0; i < N_ROADS; i++) {
      for (let j = 0; j < N_ROADS; j++) {
        const x = roadPos(i);
        const z = roadPos(j);
        if (Math.abs(x - ego.x) > REACH || Math.abs(z - ego.z) > REACH) continue;
        const ns = LIGHT_COLOR[lightState(i, j, 'ns', t)];
        const ew = LIGHT_COLOR[lightState(i, j, 'ew', t)];
        seg(x - HALF, z - STOP_DIST, x, z - STOP_DIST, ns, 2.5);
        seg(x, z + STOP_DIST, x + HALF, z + STOP_DIST, ns, 2.5);
        seg(x - STOP_DIST, z, x - STOP_DIST, z + HALF, ew, 2.5);
        seg(x + STOP_DIST, z - HALF, x + STOP_DIST, z, ew, 2.5);
      }
    }

    // Free space found by the distance sensor, and the walls it hit
    const rayX = (k: number, d: number) => cx - Math.sin((k * 2 * Math.PI) / RAYS) * d * SCALE;
    const rayY = (k: number, d: number) => cy - Math.cos((k * 2 * Math.PI) / RAYS) * d * SCALE;
    g.fillStyle = 'rgba(64, 156, 255, 0.10)';
    g.beginPath();
    for (let k = 0; k < RAYS; k++) g.lineTo(rayX(k, scan.dist[k]), rayY(k, scan.dist[k]));
    g.fill();
    g.fillStyle = '#9fb4c9';
    for (let k = 0; k < RAYS; k++) {
      if (scan.kind[k] === HIT_BUILDING) g.fillRect(rayX(k, scan.dist[k]) - 1, rayY(k, scan.dist[k]) - 1, 2, 2);
    }

    // Range rings
    g.strokeStyle = 'rgba(255, 255, 255, 0.07)';
    g.lineWidth = 1;
    for (const ring of [25, 50, RANGE]) {
      g.beginPath();
      g.arc(cx, cy, ring * SCALE, 0, Math.PI * 2);
      g.stroke();
    }

    // Detected cars, then our own car
    const car = (x: number, y: number, turn: number, fill: string, stroke: string) => {
      g.save();
      g.translate(x, y);
      g.rotate(-turn);
      g.fillStyle = fill;
      g.strokeStyle = stroke;
      g.lineWidth = 1.2;
      g.beginPath();
      g.roundRect(-CAR_HALF_W * SCALE, -CAR_HALF_L * SCALE, CAR_HALF_W * 2 * SCALE, CAR_HALF_L * 2 * SCALE, 2.5);
      g.fill();
      g.stroke();
      g.restore();
    };
    for (const c of cars) car(X(c.x, c.z), Y(c.x, c.z), c.heading - ego.heading, '#d7dde5', '#ffffff');
    car(cx, cy, 0, '#2f81f7', '#9cc7ff');
  }
}
