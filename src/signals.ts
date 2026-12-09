import type { Axis } from './config';

export type Light = 'g' | 'y' | 'r';

const GREEN = 10;
const YELLOW = 2.5;
const ALL_RED = 2;
const HALF_CYCLE = GREEN + YELLOW + ALL_RED;
const CYCLE = HALF_CYCLE * 2;

/** State of the light at intersection (i, j) for traffic travelling along `axis`. */
export function lightState(i: number, j: number, axis: Axis, t: number): Light {
  let phase = t + ((i + j) % 2 ? HALF_CYCLE : 0);
  if (axis === 'ew') phase += HALF_CYCLE;
  phase %= CYCLE;
  if (phase < GREEN) return 'g';
  if (phase < GREEN + YELLOW) return 'y';
  return 'r';
}
