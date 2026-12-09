import * as THREE from 'three';
import './style.css';
import { AiDriver } from './ai';
import { lateralError } from './autopilot';
import { buildCity } from './city';
import { CAR_HALF_L, CAR_HALF_W } from './config';
import { Input } from './input';
import { PerceptionView } from './perception';
import { Pilot, type Mode } from './pilot';
import { FrameGrabber, IMG_H, IMG_W, Recorder, saveFile } from './recorder';
import { mulberry32 } from './rng';
import { newScan, scan, visibleCars } from './sensors';
import { Traffic, signalAhead, type Npc } from './traffic';
import { Ego } from './vehicle';

const $ = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;

// ---------------------------------------------------------------- scene

const SKY = 0xcfdbe6;
const renderer = new THREE.WebGLRenderer({ canvas: $<HTMLCanvasElement>('view'), antialias: true });
renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = THREE.PCFSoftShadowMap;
renderer.shadowMap.autoUpdate = false;

const scene = new THREE.Scene();
scene.background = new THREE.Color(SKY);
scene.fog = new THREE.Fog(SKY, 140, 560);
scene.add(new THREE.HemisphereLight(0xffffff, 0x8f9684, 2.2));
const sun = new THREE.DirectionalLight(0xfff3dd, 2.6);
sun.castShadow = true;
sun.shadow.mapSize.set(2048, 2048);
sun.shadow.bias = -0.0004;
sun.shadow.normalBias = 0.4;
Object.assign(sun.shadow.camera, { left: -110, right: 110, top: 110, bottom: -110, near: 1, far: 340 });
scene.add(sun, sun.target);

const city = buildCity();
scene.add(city.group);

const ego = new Ego();
scene.add(ego.mesh);
const traffic = new Traffic(scene, mulberry32(42), 2, ego);
const input = new Input();
const pilot = new Pilot(mulberry32(7));

/** The sun's shadow area follows the car. */
function aimSun() {
  sun.position.set(ego.x + 70, 120, ego.z + 50);
  sun.target.position.set(ego.x, 0, ego.z);
  sun.target.updateMatrixWorld();
}

const grabber = new FrameGrabber(renderer, scene, aimSun);
const recorder = new Recorder();
const ai = new AiDriver();
const aiFrame = new Uint8Array(IMG_W * IMG_H * 3);

// ---------------------------------------------------------------- simulation

const MODE_ID: Record<Mode, number> = { manual: 0, autopilot: 1, ai: 2 };
const LIGHT_ID = { g: 0, y: 1, r: 2 } as const;
/** Further than this from the lane's centre counts as the AI leaving its lane. */
const LANE_LIMIT = 2.6;
/** Seconds the AI may stand still when the road ahead is clear before it counts as stuck. */
const STUCK_AFTER = 6;
let waiting = 0;

const lidar = newScan();
let seen: Npc[] = [];
let signal: ReturnType<typeof signalAhead> = null;
let simTime = 0;
let redRuns = 0;
let lastRunKey = '';
let aiFails = 0;
let recording = false;
let nextShot = 0;
let nextInfer = 0;
/** True while a fast background job (collecting or testing) is stepping the world itself. */
let busy = false;

function shoot() {
  grabber.grab(ego, recorder.slot());
  const s = signalAhead(ego, simTime);
  recorder.commit([
    pilot.episode, simTime, ego.x, ego.z, ego.heading, ego.v,
    pilot.label.steerAngle, pilot.label.accel, ego.steer, MODE_ID[pilot.mode],
    s ? LIGHT_ID[s.state] : -1, s ? s.dist : -1, pilot.disturbed ? 1 : 0,
    pilot.route ? lateralError(pilot.route, ego) : 0,
  ]);
  nextShot = simTime + (Math.abs(ego.v) < 0.1 ? 0.5 : 0.1);
}

/** Advances the world by `dt` seconds. Drawing is separate, so tests and fast jobs can step it directly. */
function step(dt: number, sensors = true) {
  simTime += dt;
  const crashes = ego.collisions;
  const cmd = pilot.command(ego, traffic.npcs, simTime, input);
  const due = recording && simTime >= nextShot;
  // With a teacher, the image and the teacher's answer belong to the moment before the move.
  if (due && pilot.mode !== 'manual') shoot();
  ego.update(dt, cmd, city.buildings, traffic.npcs);
  if (pilot.mode === 'manual') {
    pilot.label = { steerAngle: ego.steer, accel: ego.accel };
    if (due) shoot();
  }
  traffic.update(dt, simTime, ego);
  city.updateSignals(simTime);

  if (sensors) {
    scan(ego, city.buildings, traffic.npcs, lidar);
    seen = visibleCars(ego, traffic.npcs);
  }

  signal = signalAhead(ego, simTime);
  if (!signal || signal.key !== lastRunKey) lastRunKey = '';
  if (signal && signal.dist < 0 && signal.state === 'r' && ego.v > 1 && !lastRunKey) {
    redRuns++;
    lastRunKey = signal.key;
  }

  // If the AI crashes, leaves its lane, or sits still while the autopilot would drive on,
  // count it as a failure and put the car back on a road.
  if (pilot.mode === 'ai' && pilot.route) {
    // Waiting at a red or yellow light is fine, even if the car stopped short of the line.
    const mustWait = signal !== null && signal.state !== 'g' && signal.dist < 40;
    waiting = ego.v < 0.2 && pilot.label.accel > 1 && !mustWait ? waiting + dt : 0;
    if (ego.collisions > crashes || Math.abs(lateralError(pilot.route, ego)) > LANE_LIMIT || waiting > STUCK_AFTER) {
      aiFails++;
      waiting = 0;
      pilot.respawn(ego, traffic.npcs, simTime);
    }
  }
}

/** Lets the page breathe during a long job. Unlike timers, this is not slowed down in a hidden tab. */
const pause = () =>
  new Promise<void>((resolve) => {
    const channel = new MessageChannel();
    channel.port1.onmessage = () => resolve();
    channel.port2.postMessage(0);
  });

const FAST_DT = 1 / 30;
let stopJob = false;

/** Lets the autopilot drive much faster than real time while recording, until `target` images are stored. */
async function collect(target: number) {
  busy = true;
  stopJob = false;
  recording = true;
  pilot.disturb = true;
  setMode('autopilot');
  let last = performance.now();
  while (!stopJob && recorder.frames < target) {
    step(FAST_DT, false);
    if (performance.now() - last > 40) {
      refreshControls();
      await pause();
      last = performance.now();
    }
  }
  pilot.disturb = false;
  recording = false;
  busy = false;
  refreshControls();
}

export interface TestResult {
  seconds: number;
  km: number;
  crashesOrLaneExits: number;
  redLightsRun: number;
  averageLaneErrorM: number;
  averageSpeedKmh: number;
}

/**
 * Lets the AI drive faster than real time. Stops after `seconds` of simulated time, or, when
 * `recordUntil` is given, once that many images are stored.
 */
async function driveAi(seconds: number, recordUntil = 0): Promise<TestResult> {
  busy = true;
  stopJob = false;
  recording = recordUntil > 0;
  setMode('ai');
  pilot.respawn(ego, traffic.npcs, simTime);
  const start = { fails: aiFails, red: redRuns };
  let steps = 0;
  let metres = 0;
  let laneError = 0;
  let last = performance.now();
  const more = () => (recordUntil > 0 ? recorder.frames < recordUntil : steps * FAST_DT < seconds);
  while (!stopJob && more()) {
    if (steps % 3 === 0) {
      grabber.grab(ego, aiFrame);
      pilot.aiOut = await ai.infer(aiFrame, ego.v);
    }
    step(FAST_DT, false);
    steps++;
    metres += Math.abs(ego.v) * FAST_DT;
    if (pilot.route) laneError += Math.abs(lateralError(pilot.route, ego));
    if (performance.now() - last > 40) {
      if (recording) refreshControls();
      await pause();
      last = performance.now();
    }
  }
  recording = false;
  busy = false;
  refreshControls();
  const time = steps * FAST_DT;
  return {
    seconds: Math.round(time),
    km: +(metres / 1000).toFixed(2),
    crashesOrLaneExits: aiFails - start.fails,
    redLightsRun: redRuns - start.red,
    averageLaneErrorM: +(laneError / Math.max(1, steps)).toFixed(2),
    averageSpeedKmh: +((metres / Math.max(1e-6, time)) * 3.6).toFixed(1),
  };
}

/** Lets the AI drive for `seconds` of simulated time and scores it. */
const testAi = (seconds: number) => driveAi(seconds);

/**
 * Lets the AI drive while recording what the autopilot would have done at each moment.
 * This captures the situations the AI gets itself into, such as arriving too fast at a red
 * light, which the autopilot never shows it. Training on both datasets fixes those mistakes.
 */
const collectCorrections = (target: number) => driveAi(Infinity, target);

// ---------------------------------------------------------------- controls

const COLLECT_TARGET = 20_000;
const statusEl = $('status');
const framesEl = $('frames');
const recBtn = $<HTMLButtonElement>('rec');
const collectBtn = $<HTMLButtonElement>('collect');
const saveBtn = $<HTMLButtonElement>('save');
const testBtn = $<HTMLButtonElement>('test');
const fixBtn = $<HTMLButtonElement>('fix');
const modeBtns = [...document.querySelectorAll<HTMLButtonElement>('button[data-mode]')];
const say = (text: string) => (statusEl.textContent = text);

function setMode(mode: Mode) {
  if (mode === 'ai' && !ai.ready) return;
  pilot.setMode(mode, ego);
  nextInfer = 0;
  refreshControls();
}

function refreshControls() {
  for (const b of modeBtns) {
    b.classList.toggle('on', b.dataset.mode === pilot.mode);
    if (b.dataset.mode === 'ai') b.disabled = !ai.ready;
  }
  const collecting = busy && recording && pilot.mode === 'autopilot';
  recBtn.textContent = recording && !busy ? 'Stop recording' : 'Record';
  recBtn.classList.toggle('live', recording && !busy);
  recBtn.disabled = busy;
  collectBtn.textContent = collecting ? 'Stop collecting' : 'Collect automatically';
  collectBtn.classList.toggle('live', collecting);
  collectBtn.disabled = busy && !collecting;
  saveBtn.disabled = busy || recording || recorder.frames === 0;
  testBtn.disabled = !ai.ready || busy;
  const fixing = busy && recording && pilot.mode === 'ai';
  fixBtn.textContent = fixing ? 'Stop collecting' : 'Collect AI corrections';
  fixBtn.classList.toggle('live', fixing);
  fixBtn.disabled = !ai.ready || (busy && !fixing);
  if (fixing) collectBtn.disabled = true;
  framesEl.textContent = `${recorder.frames.toLocaleString('en')} images`;
}

for (const b of modeBtns) b.addEventListener('click', () => !busy && setMode(b.dataset.mode as Mode));

recBtn.addEventListener('click', () => {
  recording = !recording;
  nextShot = 0;
  say(recording ? 'Recording. Drive, or switch to Autopilot.' : 'Recording stopped. Press Save to keep the images.');
  refreshControls();
});

collectBtn.addEventListener('click', async () => {
  if (busy) {
    stopJob = true;
    return;
  }
  say(`Collecting up to ${COLLECT_TARGET.toLocaleString('en')} images with the autopilot…`);
  await collect(COLLECT_TARGET);
  say('Collecting finished. Press Save to write the dataset.');
});

saveBtn.addEventListener('click', async () => {
  const count = recorder.frames;
  say('Saving…');
  const stamp = new Date().toISOString().replace(/[-:]/g, '').replace('T', '-').slice(0, 15);
  const where = await saveFile(recorder.finish(), `octodrive-${stamp}.npz`);
  say(`Saved ${count.toLocaleString('en')} images to ${where}.`);
  refreshControls();
});

async function loadModel(bytes: ArrayBuffer, name: string) {
  try {
    await ai.load(bytes, name);
    say(`Model "${name}" loaded. Choose "AI model" to let it drive.`);
  } catch (err) {
    say(`Could not load the model: ${(err as Error).message}`);
  }
  refreshControls();
}

const modelFile = $<HTMLInputElement>('modelFile');
$('load').addEventListener('click', () => modelFile.click());
modelFile.addEventListener('change', async () => {
  const file = modelFile.files?.[0];
  if (file) await loadModel(await file.arrayBuffer(), file.name);
});

testBtn.addEventListener('click', async () => {
  say('Testing the AI for 5 simulated minutes…');
  refreshControls();
  const r = await testAi(300);
  say(
    `Test: ${r.km} km in ${r.seconds} s. Crashes or lane exits: ${r.crashesOrLaneExits}. ` +
      `Red lights run: ${r.redLightsRun}. Average distance from lane centre: ${r.averageLaneErrorM} m.`,
  );
  refreshControls();
});

fixBtn.addEventListener('click', async () => {
  if (busy) {
    stopJob = true;
    return;
  }
  say('The AI is driving while the autopilot notes what it should have done…');
  const r = await collectCorrections(recorder.frames + 10_000);
  say(`Collected corrections over ${r.km} km. Press Save, then train again on all your data files.`);
});

// Buttons must not keep the keyboard focus, or Space would press them again.
document.addEventListener('click', (e) => (e.target as HTMLElement).closest('button')?.blur());

// A model placed at public/models/driver.onnx is loaded at start-up.
fetch('/models/driver.onnx')
  .then(async (res) => {
    if (res.ok && !res.headers.get('content-type')?.includes('html')) {
      await loadModel(await res.arrayBuffer(), 'driver.onnx');
    }
  })
  .catch(() => {});

// ---------------------------------------------------------------- drawing

const mainCam = new THREE.PerspectiveCamera(58, 1, 0.5, 900);
const frontCam = new THREE.PerspectiveCamera(70, 16 / 9, 0.3, 700);
const VIEWS = ['chase', 'top', 'driver'] as const;
let view = 0;
let camReady = false;

const seeView = new PerceptionView($<HTMLCanvasElement>('see'), city.segments);
const camBox = $('camBox');
const overlay = $<HTMLCanvasElement>('camOverlay');
const og = overlay.getContext('2d')!;
const overlayDpr = Math.min(devicePixelRatio, 2);
overlay.width = 320 * overlayDpr;
overlay.height = 180 * overlayDpr;
og.scale(overlayDpr, overlayDpr);

function resize() {
  renderer.setSize(innerWidth, innerHeight, false);
  mainCam.aspect = innerWidth / innerHeight;
  mainCam.updateProjectionMatrix();
}
addEventListener('resize', resize);
resize();

const fwd = new THREE.Vector3();
const want = new THREE.Vector3();
const look = new THREE.Vector3();
let lastX = ego.x;
let lastZ = ego.z;

function placeCameras(dt: number) {
  fwd.set(Math.sin(ego.heading), 0, Math.cos(ego.heading));
  // After a respawn the car jumps, so the chase camera must jump with it.
  if (Math.hypot(ego.x - lastX, ego.z - lastZ) > 8) camReady = false;
  lastX = ego.x;
  lastZ = ego.z;

  frontCam.position.set(ego.x, 1.3, ego.z).addScaledVector(fwd, 1.9);
  look.set(ego.x, 1.2, ego.z).addScaledVector(fwd, 20);
  frontCam.lookAt(look);
  frontCam.updateMatrixWorld();

  const mode = VIEWS[view];
  mainCam.up.set(0, 1, 0);
  if (mode === 'chase') {
    want.set(ego.x, 4.4, ego.z).addScaledVector(fwd, -9.5);
    if (camReady) mainCam.position.lerp(want, 1 - Math.exp(-6 * dt));
    else mainCam.position.copy(want);
    look.set(ego.x, 1.3, ego.z).addScaledVector(fwd, 6);
    mainCam.lookAt(look);
  } else if (mode === 'top') {
    mainCam.up.copy(fwd);
    mainCam.position.set(ego.x, 85, ego.z);
    mainCam.lookAt(ego.x, 0, ego.z);
  } else {
    mainCam.position.copy(frontCam.position);
    mainCam.quaternion.copy(frontCam.quaternion);
  }
  camReady = true;
  aimSun();
}

const corner = new THREE.Vector3();

/** Draws a box and distance label around each detected car on the camera image. */
function drawDetections(cars: Npc[]) {
  og.clearRect(0, 0, 320, 180);
  og.font = '600 10px system-ui, sans-serif';
  og.lineWidth = 1.5;
  for (const c of cars) {
    const dx = c.x - ego.x;
    const dz = c.z - ego.z;
    if (dx * fwd.x + dz * fwd.z < 4) continue;
    const sin = Math.sin(c.heading);
    const cos = Math.cos(c.heading);
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    let behind = false;
    for (const side of [-CAR_HALF_W, CAR_HALF_W]) {
      for (const along of [-CAR_HALF_L, CAR_HALF_L]) {
        for (const up of [0, 1.45]) {
          corner.set(c.x + along * sin - side * cos, up, c.z + along * cos + side * sin).project(frontCam);
          if (corner.z > 1) behind = true;
          const sx = (corner.x * 0.5 + 0.5) * 320;
          const sy = (-corner.y * 0.5 + 0.5) * 180;
          x0 = Math.min(x0, sx);
          x1 = Math.max(x1, sx);
          y0 = Math.min(y0, sy);
          y1 = Math.max(y1, sy);
        }
      }
    }
    if (behind || x1 < 0 || x0 > 320) continue;
    og.strokeStyle = og.fillStyle = '#5ac8fa';
    og.strokeRect(x0, y0, x1 - x0, y1 - y0);
    og.fillText(`car ${Math.hypot(dx, dz).toFixed(0)} m`, Math.max(2, x0), Math.max(10, y0 - 3));
  }
}

const SIGNAL_TEXT = { r: 'Red', y: 'Yellow', g: 'Green' } as const;
const SIGNAL_COLOR = { r: '#ff453a', y: '#ffd60a', g: '#32d74b' } as const;
const kmh = $('kmh'), sigDot = $('sigDot'), sigTxt = $('sigTxt');
const colEl = $('col'), redEl = $('red'), detEl = $('det'), crashEl = $('crash');
let last = performance.now();

function frame(now: number) {
  const dt = Math.min((now - last) / 1000, 1 / 30);
  last = now;

  if (input.took('KeyC')) view = (view + 1) % VIEWS.length;
  if (!busy) {
    if (input.took('KeyR')) {
      setMode('manual');
      ego.reset();
    }
    // About ten times a second, show the AI the camera image and take its answer.
    if (pilot.mode === 'ai' && ai.ready && !ai.busy && simTime >= nextInfer) {
      nextInfer = simTime + 0.1;
      grabber.grab(ego, aiFrame);
      ai.infer(aiFrame, ego.v).then((out) => (pilot.aiOut = out));
    }
    step(dt);
  } else {
    scan(ego, city.buildings, traffic.npcs, lidar);
    seen = visibleCars(ego, traffic.npcs);
  }

  placeCameras(dt);
  const w = innerWidth;
  const h = innerHeight;
  renderer.setScissorTest(false);
  renderer.setViewport(0, 0, w, h);
  renderer.shadowMap.needsUpdate = true;
  renderer.render(scene, mainCam);

  // The front camera image goes in its panel, drawn over the main view.
  const box = camBox.getBoundingClientRect();
  renderer.setScissorTest(true);
  renderer.setScissor(box.left, h - box.bottom, box.width, box.height);
  renderer.setViewport(box.left, h - box.bottom, box.width, box.height);
  renderer.render(scene, frontCam);

  drawDetections(seen);
  seeView.draw(ego, lidar, seen, simTime);

  kmh.textContent = Math.abs(ego.v * 3.6).toFixed(0);
  colEl.textContent = String(ego.collisions);
  redEl.textContent = String(redRuns);
  detEl.textContent = String(seen.length);
  crashEl.classList.toggle('on', ego.crashFlash > 0 && pilot.mode === 'manual');
  if (recording) framesEl.textContent = `${recorder.frames.toLocaleString('en')} images`;
  if (signal && signal.dist > -2) {
    sigDot.style.background = SIGNAL_COLOR[signal.state];
    sigTxt.textContent = `${SIGNAL_TEXT[signal.state]} light in ${Math.max(0, signal.dist).toFixed(0)} m`;
  } else {
    sigDot.style.background = '#4b5563';
    sigTxt.textContent = 'No traffic light ahead';
  }

  requestAnimationFrame(frame);
}
requestAnimationFrame(frame);
refreshControls();

// Handle for tests and scripts.
Object.assign(window, {
  sim: {
    ego, traffic, input, lidar, pilot, recorder, grabber, ai,
    step, setMode, collect, testAi, collectCorrections, loadModel,
    save: () => saveBtn.click(),
    stats: () => ({ time: simTime, redRuns, aiFails, seen: seen.length, signal, frames: recorder.frames }),
  },
});
