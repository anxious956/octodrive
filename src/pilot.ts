import { N_ROADS, STOP_DIST, roadPos } from './config';
import {
  CRUISE_SPEED, expert, nearestRoute, nextStop, pastEnd, routeHeading, routePoint, type Route,
} from './autopilot';
import type { Input } from './input';
import { HI, LO, type Npc } from './traffic';
import type { Command, DirectCommand, Ego } from './vehicle';

export type Mode = 'manual' | 'autopilot' | 'ai';

/** Decides who drives the car each step: the user, the rule-based autopilot or the AI model. */
export class Pilot {
  mode: Mode = 'manual';
  route: Route | null = null;
  /** What the teacher would do right now. This is what the AI is trained to output. */
  label: DirectCommand = { steerAngle: 0, accel: 0 };
  /** The AI model's latest output. */
  aiOut: DirectCommand = { steerAngle: 0, accel: 0 };
  /**
   * While collecting data, push the steering off course now and then. The recorded label
   * stays the teacher's correction, so the AI also learns how to get back into its lane.
   */
  disturb = false;
  /** True while the steering is being pushed off course. */
  disturbed = false;
  /** Counts runs; each respawn starts a new one. */
  episode = 0;

  private nudge = 0;
  private nudgeUntil = 0;
  private nextNudge = 0;
  private episodeStart = 0;

  constructor(private rnd: () => number) {}

  setMode(mode: Mode, ego: Ego) {
    this.mode = mode;
    this.route = mode === 'manual' ? null : nearestRoute(ego);
    this.disturbed = false;
  }

  command(ego: Ego, npcs: Npc[], t: number, input: Input): Command {
    if (this.mode === 'manual') return { keys: input };

    const tooLong = this.disturb && t - this.episodeStart > 45;
    if (!this.route || pastEnd(this.route, ego) || tooLong) this.respawn(ego, npcs, t);
    const teacher = expert(ego, this.route!, npcs, t);
    this.label = teacher;
    if (this.mode === 'ai') return this.aiOut;

    this.disturbed = false;
    if (this.disturb) {
      if (t >= this.nextNudge) {
        this.nudge = (this.rnd() < 0.5 ? -1 : 1) * (0.03 + this.rnd() * 0.05);
        this.nudgeUntil = t + 0.4 + this.rnd() * 0.6;
        this.nextNudge = this.nudgeUntil + 3 + this.rnd() * 5;
      }
      if (t < this.nudgeUntil) {
        this.disturbed = true;
        return { steerAngle: teacher.steerAngle + this.nudge, accel: teacher.accel };
      }
    }
    return teacher;
  }

  /** Moves the car to a random free spot on a random lane and starts a new run. */
  respawn(ego: Ego, npcs: Npc[], t: number) {
    const rnd = this.rnd;
    for (let attempt = 0; attempt < 200; attempt++) {
      const route: Route = {
        axis: rnd() < 0.5 ? 'ns' : 'ew',
        road: Math.floor(rnd() * N_ROADS),
        dir: rnd() < 0.5 ? 1 : -1,
        lane: rnd() < 0.5 ? 0 : 1,
      };
      const fromStart = 15 + rnd() * (HI - LO - 140);
      const s = route.dir > 0 ? LO + fromStart : HI - fromStart;
      let inJunction = false;
      for (let k = 0; k < N_ROADS; k++) if (Math.abs(s - roadPos(k)) < STOP_DIST + 1) inJunction = true;
      if (inJunction) continue;

      const left = this.disturb ? (rnd() - 0.5) * 1.0 : 0;
      const turn = this.disturb ? (rnd() - 0.5) * 0.1 : 0;
      const at = routePoint(route, s, left);
      if (npcs.some((n) => Math.hypot(n.x - at.x, n.z - at.z) < 18)) continue;

      // Start well before the next light, and no faster than gentle braking could still stop for it.
      const room = nextStop(route, s).dist - 4;
      if (room < 30) continue;
      const v = Math.min(rnd() * CRUISE_SPEED, Math.sqrt(2 * 1.5 * room));
      ego.place(at.x, at.z, routeHeading(route) + turn, v);
      this.route = route;
      this.episode++;
      this.episodeStart = t;
      this.nudgeUntil = 0;
      this.nextNudge = t + 2 + rnd() * 4;
      return;
    }
  }
}
