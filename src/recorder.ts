import * as THREE from 'three';
import { Zip, ZipDeflate } from 'fflate';
import type { Pose } from './config';

/**
 * The AI sees two camera views stacked into one image: a wide view on top, and below it a
 * narrow long-range view that makes distant traffic lights several pixels across.
 */
export const IMG_W = 200;
const VIEW_H = 88;
export const IMG_H = VIEW_H * 2;
const FRAME_BYTES = IMG_W * IMG_H * 3;
/** Vertical field of view of each camera, in degrees. */
const WIDE_FOV = 40;
const NARROW_FOV = 12;
/** The narrow camera looks slightly up, where distant traffic lights are. */
const NARROW_TILT = 3;

/** One row of numbers is saved with every image. */
export const STATE_COLUMNS = [
  'episode', 'time', 'x', 'z', 'heading', 'speed',
  'steer_label', 'accel_label', 'steer_actual', 'mode',
  'light', 'light_dist', 'disturbed', 'lane_error',
] as const;
const COLS = STATE_COLUMNS.length;

/** Rendered colours come back linear; convert them to normal screen (sRGB) values. */
const TO_SRGB = new Uint8Array(256);
for (let i = 0; i < 256; i++) {
  const c = i / 255;
  TO_SRGB[i] = Math.round(255 * (c <= 0.0031308 ? 12.92 * c : 1.055 * c ** (1 / 2.4) - 0.055));
}

/** Renders the small camera image that is recorded and fed to the AI. */
export class FrameGrabber {
  readonly wide = new THREE.PerspectiveCamera(WIDE_FOV, IMG_W / VIEW_H, 0.3, 700);
  readonly narrow = new THREE.PerspectiveCamera(NARROW_FOV, IMG_W / VIEW_H, 0.3, 700);
  private target = new THREE.WebGLRenderTarget(IMG_W, VIEW_H, { samples: 4 });
  private rgba = new Uint8Array(IMG_W * VIEW_H * 4);
  private look = new THREE.Vector3();

  /** `prepare` runs before each render, to move lights that follow the car. */
  constructor(
    private renderer: THREE.WebGLRenderer,
    private scene: THREE.Scene,
    private prepare: () => void,
  ) {}

  /** Writes the stacked camera image into `out` as RGB bytes, top row first. */
  grab(ego: Pose, out: Uint8Array) {
    const sin = Math.sin(ego.heading);
    const cos = Math.cos(ego.heading);
    for (const cam of [this.wide, this.narrow]) {
      cam.position.set(ego.x + sin * 1.9, 1.3, ego.z + cos * 1.9);
      const rise = cam === this.narrow ? 30 * Math.tan((NARROW_TILT * Math.PI) / 180) : 0;
      cam.lookAt(this.look.set(ego.x + sin * 30, 1.3 + rise, ego.z + cos * 30));
    }

    this.prepare();
    this.renderer.shadowMap.needsUpdate = true;
    this.view(this.wide, out, 0);
    this.view(this.narrow, out, IMG_W * VIEW_H * 3);
  }

  private view(camera: THREE.Camera, out: Uint8Array, offset: number) {
    const before = this.renderer.getRenderTarget();
    this.renderer.setRenderTarget(this.target);
    this.renderer.render(this.scene, camera);
    this.renderer.setRenderTarget(before);
    this.renderer.readRenderTargetPixels(this.target, 0, 0, IMG_W, VIEW_H, this.rgba);

    // The GPU returns rows bottom-up with an alpha channel.
    let o = offset;
    for (let y = VIEW_H - 1; y >= 0; y--) {
      let i = y * IMG_W * 4;
      for (let x = 0; x < IMG_W; x++, i += 4) {
        out[o++] = TO_SRGB[this.rgba[i]];
        out[o++] = TO_SRGB[this.rgba[i + 1]];
        out[o++] = TO_SRGB[this.rgba[i + 2]];
      }
    }
  }
}

/** Header of a NumPy .npy file. */
function npyHeader(descr: string, shape: number[]) {
  let dict = `{'descr': '${descr}', 'fortran_order': False, 'shape': (${shape.join(', ')},), }`;
  dict += ' '.repeat((64 - ((10 + dict.length + 1) % 64)) % 64) + '\n';
  const out = new Uint8Array(10 + dict.length);
  out.set([0x93, 0x4e, 0x55, 0x4d, 0x50, 0x59, 1, 0, dict.length & 255, dict.length >> 8]);
  for (let i = 0; i < dict.length; i++) out[10 + i] = dict.charCodeAt(i);
  return out;
}

/** Images per block. Each full block is compressed straight away to keep memory use low. */
const BLOCK = 2000;

/**
 * Collects images and their numbers, and packs them into one .npz file that
 * NumPy opens directly: images_000, state_000, images_001, state_001, ...
 */
export class Recorder {
  frames = 0;
  private images: Uint8Array | null = null;
  private state = new Float32Array(BLOCK * COLS);
  private filled = 0;
  private blocks = 0;
  private parts: Uint8Array[] = [];
  private zip = this.newZip();

  private newZip() {
    const zip = new Zip();
    zip.ondata = (err, data) => {
      if (err) throw err;
      this.parts.push(data);
    };
    return zip;
  }

  /** Where to write the next image's pixels. Follow with `commit`. */
  slot() {
    this.images ??= new Uint8Array(BLOCK * FRAME_BYTES);
    return this.images.subarray(this.filled * FRAME_BYTES, (this.filled + 1) * FRAME_BYTES);
  }

  commit(row: number[]) {
    this.state.set(row, this.filled * COLS);
    this.filled++;
    this.frames++;
    if (this.filled === BLOCK) this.flush();
  }

  private flush() {
    if (!this.filled || !this.images) return;
    const id = String(this.blocks++).padStart(3, '0');
    const add = (name: string, header: Uint8Array, body: Uint8Array) => {
      const file = new ZipDeflate(name, { level: 1 });
      this.zip.add(file);
      file.push(header);
      const STEP = 8 << 20;
      for (let at = 0; at < body.length; at += STEP) {
        file.push(body.subarray(at, at + STEP), at + STEP >= body.length);
      }
    };
    add(`images_${id}.npy`, npyHeader('|u1', [this.filled, IMG_H, IMG_W, 3]), this.images.subarray(0, this.filled * FRAME_BYTES));
    const numbers = this.state.subarray(0, this.filled * COLS);
    add(`state_${id}.npy`, npyHeader('<f4', [this.filled, COLS]), new Uint8Array(numbers.buffer, 0, numbers.byteLength));
    this.filled = 0;
  }

  /** Finishes the file and starts a new, empty recording. */
  finish(): Blob {
    this.flush();
    this.zip.end();
    const blob = new Blob(this.parts as BlobPart[], { type: 'application/octet-stream' });
    this.parts = [];
    this.zip = this.newZip();
    this.frames = 0;
    this.blocks = 0;
    return blob;
  }
}

/**
 * Saves a file. With the development server it goes straight into the project's
 * `data` folder; otherwise the browser downloads it.
 */
export async function saveFile(blob: Blob, name: string): Promise<string> {
  try {
    const res = await fetch(`/api/save/${encodeURIComponent(name)}`, { method: 'POST', body: blob });
    if (res.ok && res.headers.get('content-type')?.includes('json')) {
      return ((await res.json()) as { path: string }).path;
    }
  } catch {
    // No save endpoint here; fall through to a normal download.
  }
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 60_000);
  return `your Downloads folder as ${name}`;
}
