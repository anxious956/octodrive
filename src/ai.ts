import * as ort from 'onnxruntime-web/wasm';
import { IMG_H, IMG_W } from './recorder';
import type { DirectCommand } from './vehicle';

// The runtime's own files are copied to public/ort by scripts/copy-ort.mjs. The address must be
// complete: Vite's development server refuses a path-only import of a file in public/.
ort.env.wasm.wasmPaths = new URL('/ort/', location.href).href;
ort.env.wasm.numThreads = 1;

/**
 * Runs a trained driving model (an .onnx file) in the browser.
 * Inputs: `image` [1, 176, 200, 3] (wide view above, narrow view below) with values 0-255, and `speed` [1, 1] in m/s.
 * Output: `control` [1, 2] = steering angle in radians and acceleration in m/s².
 */
export class AiDriver {
  name = '';
  busy = false;
  private session: ort.InferenceSession | null = null;
  private image = new Float32Array(IMG_W * IMG_H * 3);
  private speed = new Float32Array(1);

  get ready() {
    return this.session !== null;
  }

  async load(bytes: ArrayBuffer, name: string) {
    this.session = await ort.InferenceSession.create(new Uint8Array(bytes));
    this.name = name;
  }

  async infer(frame: Uint8Array, speed: number): Promise<DirectCommand> {
    if (!this.session) throw new Error('No model loaded');
    this.busy = true;
    try {
      this.image.set(frame);
      this.speed[0] = speed;
      const out = await this.session.run({
        image: new ort.Tensor('float32', this.image, [1, IMG_H, IMG_W, 3]),
        speed: new ort.Tensor('float32', this.speed, [1, 1]),
      });
      const control = out.control.data as Float32Array;
      return { steerAngle: control[0], accel: control[1] };
    } finally {
      this.busy = false;
    }
  }
}
