const DRIVE_KEYS = ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Space'];

export class Input {
  keys = new Set<string>();
  private pressed = new Set<string>();

  constructor() {
    addEventListener('keydown', (e) => {
      if (!this.keys.has(e.code)) this.pressed.add(e.code);
      this.keys.add(e.code);
      if (DRIVE_KEYS.includes(e.code)) e.preventDefault();
    });
    addEventListener('keyup', (e) => this.keys.delete(e.code));
    addEventListener('blur', () => this.keys.clear());
  }

  private any(...codes: string[]) {
    return codes.some((c) => this.keys.has(c));
  }

  get throttle() {
    return this.any('KeyW', 'ArrowUp');
  }
  get brake() {
    return this.any('KeyS', 'ArrowDown');
  }
  get handbrake() {
    return this.any('Space');
  }
  /** +1 is left, -1 is right. */
  get steer() {
    return (this.any('KeyA', 'ArrowLeft') ? 1 : 0) - (this.any('KeyD', 'ArrowRight') ? 1 : 0);
  }

  /** True once per key press. */
  took(code: string) {
    return this.pressed.delete(code);
  }
}
