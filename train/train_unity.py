# %% [markdown]
# # OctoDrive (Unity): train the driving model
#
# Teaches a small neural network to drive in the Unity city by copying its autopilot.
#
# **Input:** the windscreen camera picture (160 x 80), the car's speed, and what the route says to do at
# the next junction (left, straight on, right).
# **Output:** a steering angle and an acceleration; and, as helpers that make it look at the right things,
# the colour of the light ahead and how far away the nearest thing in front is.
#
# How to use it:
# 1. Record data with Unity closed (see unity/Assets/OctoDrive/Editor/DataRecorder.cs), or take the
#    packed file `unity-data.npz` this script writes the first time it reads a recording.
# 2. Locally: `python train/train_unity.py` (reads every recording under data/unity).
#    On Colab: upload `unity-data.npz` to the Drive folder `octodrive`, pick a GPU, Run all.
# 3. It writes `driver_unity.bytes` (for the Unity sim: copy into unity/Assets/OctoDrive/Resources)
#    and `driver_unity.onnx`.

# %%
import glob
import json
import os
import struct
import sys
import time

import numpy as np
import torch
import torch.nn as nn
import torch.nn.functional as F

IN_COLAB = "google.colab" in sys.modules
HERE = os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals() else os.getcwd()
DATA = os.environ.get("OCTODRIVE_DATA", "")
OUT_DIR = os.environ.get("OCTODRIVE_OUT", os.path.join(HERE, "out-unity"))
EPOCHS = int(os.environ.get("OCTODRIVE_EPOCHS", "25"))
BATCH = int(os.environ.get("OCTODRIVE_BATCH", "128"))
W, H = 160, 80
STEER_SCALE, ACCEL_SCALE, SPEED_SCALE, DIST_SCALE = 0.3, 3.0, 15.0, 60.0
LIGHTS = ["None", "Red", "Yellow", "Green"]
SEED = 0

device = "cuda" if torch.cuda.is_available() else "cpu"
print("Training on:", torch.cuda.get_device_name(0) if device == "cuda" else "CPU (slow)")
os.makedirs(OUT_DIR, exist_ok=True)

# %% [markdown]
# ## 1. Read the recordings
# A recording is a folder with `labels.jsonl` and `images/`. Reading thousands of pictures is slow, so the
# first time they are packed into one `unity-data.npz`; that file is what goes to Colab.

# %%
if not DATA:
    if IN_COLAB:
        from google.colab import drive

        drive.mount("/content/drive")
        DATA = "/content/drive/MyDrive/octodrive/unity-data.npz"
    else:
        DATA = os.path.join(HERE, "..", "data", "unity")


COMMANDS = ["turn left", "straight on", "turn right", "lane to the left", "lane to the right"]
PACK_VERSION = 2


def nearest_ahead(d):
    """Distance (m) to the nearest car, two-wheeler, person or animal in the middle third of the picture."""
    best = DIST_SCALE
    for o in d["objects"]:
        cx = (o["box"][0] + o["box"][2]) / 2
        if 320 * 0.36 < cx < 320 * 0.64:
            best = min(best, o["dist"])
    return best


def pack(folder):
    from PIL import Image

    runs = sorted(glob.glob(os.path.join(folder, "*", "labels.jsonl")))
    if not runs:
        raise SystemExit(f"No recordings under {folder}")
    images, rows = [], []
    for run in runs:
        base = os.path.dirname(run)
        for line in open(run, encoding="utf-8"):
            try:
                d = json.loads(line)
            except json.JSONDecodeError:  # a recording that was stopped mid-line
                continue
            if d["reverse"] or d["crash"] or not os.path.exists(os.path.join(base, d["image"])):
                continue
            # Recordings from before the route command was written with each picture are left out, and so are
            # the stretches the autopilot keeps for itself (a siren behind, a DUR or YOL VER sign, the
            # roundabout): one camera looking ahead cannot see what decides the driving there.
            if "cmd" not in d or d.get("own"):
                continue
            im = Image.open(os.path.join(base, d["image"])).convert("RGB").resize((W, H), Image.BOX)
            images.append(np.asarray(im, dtype=np.uint8))
            rows.append([d["seed"], d["speed"], d["steer"], d["accel"], d["cmd"], LIGHTS.index(d["light"]),
                         nearest_ahead(d), {"Day": 0, "Night": 1, "Rain": 2}[d["mood"]], 1 if d.get("recovering") else 0])
        print(f"  {base}: {len(rows)} pictures so far")
    if not rows:
        raise SystemExit(f"No pictures to train on under {folder} (recordings made before the route command was saved are left out: record again)")
    out = os.path.join(folder, "unity-data.npz")
    np.savez_compressed(out, images=np.stack(images), rows=np.array(rows, dtype=np.float32), version=PACK_VERSION)
    print("Packed into", out)
    return out


if os.path.isdir(DATA):
    packed = os.path.join(DATA, "unity-data.npz")
    newest = max((os.path.getmtime(p) for p in glob.glob(os.path.join(DATA, "*", "labels.jsonl"))), default=0)
    fresh = os.path.exists(packed) and os.path.getmtime(packed) > newest
    if fresh:
        with np.load(packed) as old:
            fresh = "version" in old.files and int(old["version"]) == PACK_VERSION
    DATA = packed if fresh else pack(DATA)

z = np.load(DATA)
images, rows = z["images"], z["rows"]
seed_of, speed, steer, accel = rows[:, 0], rows[:, 1], rows[:, 2], rows[:, 3]
cmd, light, dist, mood = rows[:, 4].astype(np.int64), rows[:, 5].astype(np.int64), rows[:, 6], rows[:, 7].astype(np.int64)
print(f"{len(images)} pictures, {len(np.unique(seed_of))} drives; steering std {steer.std():.3f}, mean speed {speed.mean() * 3.6:.0f} km/h")
print("pictures by command:", dict(zip(COMMANDS, np.bincount(cmd, minlength=len(COMMANDS)).tolist())), " lights:", dict(zip(LIGHTS, np.bincount(light, minlength=4))))
# How many separate turns and lane changes that is (a run of pictures with the same command, in one drive): a
# model that has seen two left turns has learnt those two streets, not turning.
starts = np.r_[True, (cmd[1:] != cmd[:-1]) | (seed_of[1:] != seed_of[:-1])]
print("separate events:", {COMMANDS[c]: int((starts & (cmd == c)).sum()) for c in (0, 2, 3, 4)},
      f" standing still: {(speed < 0.1).mean() * 100:.0f}% of the pictures, braking hard: {(accel < -2.5).mean() * 100:.1f}%")

# Three drives (one of each weather) are kept back to test on: cities the model never saw.
held = np.array([float(x) for x in os.environ.get("OCTODRIVE_TEST_SEEDS", "216,217,218").split(",")])
test = np.isin(seed_of, held)
if not test.any():
    drives = np.unique(seed_of)  # those drives are not here: the last fifth of what is, never all of it
    held = drives[-max(1, min(3, len(drives) // 5)):] if len(drives) > 1 else drives[:0]; test = np.isin(seed_of, held)
    if not test.any():
        test = np.arange(len(seed_of)) % 5 == 4
train = ~test
print(f"train {train.sum()}, validation {test.sum()} (drives {held.astype(int).tolist()}: the best epoch is picked on these; the test is the model driving, ModelEval)")

# %% [markdown]
# ## 2. The model
# Four convolutions and two dense layers: small enough to run on the processor inside Unity many times a second.

# %%
class Driver(nn.Module):
    def __init__(self):
        super().__init__()
        self.c1 = nn.Conv2d(3, 16, 5, 2, 2)
        self.c2 = nn.Conv2d(16, 32, 3, 2, 1)
        self.c3 = nn.Conv2d(32, 48, 3, 2, 1)
        self.c4 = nn.Conv2d(48, 64, 3, 2, 1)
        self.f1 = nn.Linear(64 * 5 * 10 + 1 + len(COMMANDS), 128)
        self.f2 = nn.Linear(128, 64)
        self.out = nn.Linear(64, 2 + 4 + 1)  # steer, accel | light (4) | distance ahead

    def forward(self, x, extra):
        x = F.relu(self.c1(x)); x = F.relu(self.c2(x)); x = F.relu(self.c3(x)); x = F.relu(self.c4(x))
        x = torch.cat([x.flatten(1), extra], 1)
        return self.out(F.relu(self.f2(F.relu(self.f1(x)))))


def batch(idx, augment):
    x = torch.from_numpy(images[idx]).to(device).permute(0, 3, 1, 2).float() / 255.0
    if augment:  # brightness and contrast: the same street at another hour
        b = x.shape[0]
        x = (x - 0.5) * (0.8 + 0.4 * torch.rand(b, 1, 1, 1, device=device)) + 0.5 + 0.16 * (torch.rand(b, 1, 1, 1, device=device) - 0.5)
        x = x.clamp(0, 1)
    extra = torch.zeros(len(idx), 1 + len(COMMANDS), device=device)
    extra[:, 0] = torch.from_numpy(speed[idx]).to(device) / SPEED_SCALE
    if augment:  # the speed hidden in three pictures of ten: "standing, so stand" is what a model learns from it otherwise
        extra[:, 0] *= (torch.rand(len(idx), device=device) > 0.3).float()
    extra[torch.arange(len(idx)), 1 + torch.from_numpy(cmd[idx]).to(device)] = 1.0
    y = torch.stack([torch.from_numpy(steer[idx]) / STEER_SCALE, torch.from_numpy(accel[idx]) / ACCEL_SCALE,
                     torch.from_numpy(dist[idx]) / DIST_SCALE], 1).to(device)
    return x, extra, y, torch.from_numpy(light[idx]).to(device)


def losses(model, idx, augment):
    x, extra, y, lt = batch(idx, augment)
    o = model(x, extra)
    # Turning is rare and matters most: frames with the wheel turned count for more.
    w = 1.0 + 4.0 * y[:, 0].abs().clamp(max=1.5)
    l_steer = (F.smooth_l1_loss(o[:, 0], y[:, 0], reduction="none", beta=0.1) * w).mean()
    l_accel = F.smooth_l1_loss(o[:, 1], y[:, 1], beta=0.3)
    l_light = F.cross_entropy(o[:, 2:6], lt)
    l_dist = F.smooth_l1_loss(o[:, 6], y[:, 2], beta=0.2)
    return l_steer * 4 + l_accel + 0.3 * l_light + 0.5 * l_dist, o, y, lt


# %% [markdown]
# ## 3. Train

# %%
torch.manual_seed(SEED); np.random.seed(SEED)
model = Driver().to(device)
opt = torch.optim.AdamW(model.parameters(), lr=1.5e-3, weight_decay=1e-4)
tr_idx, te_idx = np.where(train)[0], np.where(test)[0]
steps = EPOCHS * (len(tr_idx) // BATCH)
sched = torch.optim.lr_scheduler.OneCycleLR(opt, 3e-3, total_steps=max(1, steps))


def evaluate():
    model.eval()
    se = ae = n = right = 0.0
    with torch.no_grad():
        for i in range(0, len(te_idx), 512):
            idx = te_idx[i:i + 512]
            _, o, y, lt = losses(model, idx, False)
            se += (o[:, 0] - y[:, 0]).abs().sum().item() * STEER_SCALE
            ae += (o[:, 1] - y[:, 1]).abs().sum().item() * ACCEL_SCALE
            right += (o[:, 2:6].argmax(1) == lt).sum().item(); n += len(idx)
    model.train()
    return se / n, ae / n, right / n


best, best_state, t0 = 1e9, None, time.time()
for epoch in range(EPOCHS):
    np.random.shuffle(tr_idx)
    total = 0.0
    for i in range(0, len(tr_idx) - BATCH + 1, BATCH):
        loss, *_ = losses(model, np.sort(tr_idx[i:i + BATCH]), True)
        opt.zero_grad(); loss.backward(); opt.step(); sched.step()
        total += loss.item()
    s_err, a_err, l_acc = evaluate()
    score = s_err / 0.02 + a_err / 0.5
    if score < best:
        best, best_state = score, {k: v.detach().clone() for k, v in model.state_dict().items()}
    print(f"epoch {epoch + 1:2d}  loss {total / max(1, len(tr_idx) // BATCH):.3f}  validation: steering off by {s_err:.4f} rad, "
          f"acceleration by {a_err:.2f} m/s2, light right {l_acc * 100:.0f}%  ({time.time() - t0:.0f} s)")
model.load_state_dict(best_state)
s_err, a_err, l_acc = evaluate()
print(f"Best: steering off by {s_err:.4f} rad (always-straight would be {np.abs(steer[test]).mean():.4f}), "
      f"acceleration by {a_err:.2f} (always-zero {np.abs(accel[test]).mean():.2f}), light right {l_acc * 100:.0f}%")

# %% [markdown]
# ## 4. Save it for Unity
# `driver_unity.bytes`: the numbers of each layer, one after another, as the simulator's own small reader
# (DriverNet.cs) expects them. `driver_unity.onnx`: the same model for any other tool.

# %%
model.eval().cpu()
path = os.path.join(OUT_DIR, "driver_unity.bytes")
with open(path, "wb") as f:
    f.write(b"ODRV"); f.write(struct.pack("<iiiffff", 1, W, H, STEER_SCALE, ACCEL_SCALE, SPEED_SCALE, DIST_SCALE))
    layers = [model.c1, model.c2, model.c3, model.c4, model.f1, model.f2, model.out]
    f.write(struct.pack("<i", len(layers)))
    for layer in layers:
        w, b = layer.weight.detach().numpy().astype("<f4"), layer.bias.detach().numpy().astype("<f4")
        f.write(struct.pack("<i", w.ndim)); f.write(struct.pack("<" + "i" * w.ndim, *w.shape))
        f.write(w.tobytes()); f.write(b.tobytes())
print("Wrote", path, os.path.getsize(path) // 1024, "KB")
try:
    torch.onnx.export(model, (torch.zeros(1, 3, H, W), torch.zeros(1, 1 + len(COMMANDS))), os.path.join(OUT_DIR, "driver_unity.onnx"),
                      input_names=["image", "extra"], output_names=["out"], opset_version=17)
    print("Wrote driver_unity.onnx")
except Exception as e:  # the .bytes file is what Unity reads; the ONNX copy is a convenience
    print("ONNX export skipped:", e)
# A few known answers, so the Unity reader can be checked against this model exactly.
torch.manual_seed(1)
xs, es = torch.rand(2, 3, H, W), torch.zeros(2, 1 + len(COMMANDS))
es[0, 0], es[0, 2], es[1, 0], es[1, 4] = 0.4, 1.0, 0.7, 1.0
with torch.no_grad():
    ys = model(xs, es)
with open(os.path.join(OUT_DIR, "driver_unity_check.bin"), "wb") as f:
    f.write(xs.numpy().astype("<f4").tobytes()); f.write(es.numpy().astype("<f4").tobytes()); f.write(ys.numpy().astype("<f4").tobytes())
print("Check outputs:", ys.numpy().round(4).tolist())
if IN_COLAB:
    from google.colab import files

    files.download(path)
