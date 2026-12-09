// World layout. Units are metres. Y is up; roads lie on the XZ plane.
export const N_ROADS = 6;
export const BLOCK = 60;
export const ROAD_W = 14;
export const HALF = ROAD_W / 2;
export const PITCH = BLOCK + ROAD_W;
export const CITY = (N_ROADS - 1) * PITCH;
/** How far the roads continue past the last intersection. */
export const EXT = 260;
/** Lane centres, measured from the road's centre line (right-hand traffic). */
export const LANE_OFFSETS = [1.75, 5.25] as const;
/** Distance from an intersection's centre to the stop line. */
export const STOP_DIST = HALF + 4.2;
export const CAR_HALF_L = 2.25;
export const CAR_HALF_W = 0.95;

export const roadPos = (k: number) => k * PITCH;

/** 'ns' roads run along Z, 'ew' roads run along X. */
export type Axis = 'ns' | 'ew';

/** A pose on the ground. Heading 0 faces +Z and grows when turning left. */
export interface Pose {
  x: number;
  z: number;
  heading: number;
  v: number;
}
