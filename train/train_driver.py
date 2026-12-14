# %% [markdown]
# # OctoDrive: train the driving model
#
# This notebook teaches a neural network to drive by copying the simulator's autopilot.
#
# **Input:** a camera image (two 200 x 88 views stacked: wide above, long-range below) and the car's speed.
# **Output:** a steering angle and an acceleration.
#
# How to use it:
# 1. In the simulator, press **Collect automatically**, then **Save**. This writes an
#    `octodrive-....npz` file into the project's `data` folder.
# 2. Upload that file to a folder called `octodrive` in your Google Drive.
# 3. In Colab choose **Runtime > Change runtime type > GPU**, then **Runtime > Run all**.
# 4. The last cell downloads `driver.onnx`. In the simulator press **Load model...** and pick it.
#
# The same file also runs on your own computer: `python train/train_driver.py`.

# %%
import copy
import glob
import os
import subprocess
import sys
import time

import numpy as np
import torch
import torch.nn as nn
import torch.nn.functional as F

IN_COLAB = "google.colab" in sys.modules

# Where the recorded data is: an .npz file, a folder of them, or a pattern like data/*.npz.
DATA = os.environ.get("OCTODRIVE_DATA", "")
OUT_DIR = os.environ.get("OCTODRIVE_OUT", ".")
EPOCHS = int(os.environ.get("OCTODRIVE_EPOCHS", "30"))
# Smaller batches use less graphics memory; 4 GB laptop cards need about 96.
BATCH = int(os.environ.get("OCTODRIVE_BATCH", "256"))
# "big": the original model (about 2.6 million parameters, almost all in its first dense layer).
# "small": a 1x1 convolution first squeezes the camera features to 12 channels, so the dense
# layer is about 14 times smaller (about 0.28 million parameters in all) and memorises less.
MODEL_SIZE = os.environ.get("OCTODRIVE_MODEL", "big")
LEARNING_RATE = 2e-3
SEED = 0

device = "cuda" if torch.cuda.is_available() else "cpu"
print("Training on:", torch.cuda.get_device_name(0) if device == "cuda" else "CPU (this will be slow)")

# %% [markdown]
# ## 1. Find the data
# On Colab this connects your Google Drive and reads every `.npz` file in `MyDrive/octodrive`.

# %%
if not DATA:
    if IN_COLAB:
        from google.colab import drive

        drive.mount("/content/drive")
        DATA = "/content/drive/MyDrive/octodrive"
    else:
        DATA = "data"

if os.path.isdir(DATA):
    files = sorted(glob.glob(os.path.join(DATA, "*.npz")))
else:
    files = sorted(glob.glob(DATA))
if not files:
    raise SystemExit(f"No .npz files found in {DATA!r}. Record data in the simulator first.")
print("Data files:", *files, sep="\n  ")

# %% [markdown]
# ## 2. Load it
# Every image comes with a row of numbers. The ones used here are the speed and the
# teacher's two answers: `steer_label` and `accel_label`.

# %%
COLUMNS = [
    "episode", "time", "x", "z", "heading", "speed",
    "steer_label", "accel_label", "steer_actual", "mode",
    "light", "light_dist", "disturbed", "lane_error",
]
COL = {name: i for i, name in enumerate(COLUMNS)}


def load(paths):
    images, state = [], []
    for n, path in enumerate(paths):
        with np.load(path) as z:
            for key in sorted(k for k in z.files if k.startswith("images_")):
                rows = z[key.replace("images", "state")].copy()
                rows[:, COL["episode"]] += n * 100_000  # keep runs from different files apart
                images.append(z[key])
                state.append(rows)
    return np.concatenate(images), np.concatenate(state)


images_np, state_np = load(files)
N, H, W, _ = images_np.shape
print(f"{N:,} images of {W} x {H} pixels, from {len(np.unique(state_np[:, COL['episode']])):,} runs")

speed_np = state_np[:, COL["speed"]]
steer_np = state_np[:, COL["steer_label"]]
accel_np = state_np[:, COL["accel_label"]]
print(f"steering: {steer_np.min():+.3f} to {steer_np.max():+.3f} rad")
print(f"acceleration: {accel_np.min():+.2f} to {accel_np.max():+.2f} m/s2")
print(f"standing still in {np.mean(speed_np < 0.1):.0%} of images")

# %% [markdown]
# ## 3. Look at a few examples

# %%
import matplotlib

if not IN_COLAB:
    matplotlib.use("Agg")  # no window; pictures are saved to OUT_DIR instead
import matplotlib.pyplot as plt

os.makedirs(OUT_DIR, exist_ok=True)


def show(fig, name):
    if IN_COLAB:
        plt.show()
    else:
        fig.savefig(os.path.join(OUT_DIR, name), dpi=110, bbox_inches="tight")
        plt.close(fig)


rng = np.random.default_rng(SEED)
fig, axes = plt.subplots(2, 4, figsize=(16, 4.4))
for ax, i in zip(axes.flat, rng.choice(N, 8, replace=False)):
    ax.imshow(images_np[i])
    ax.set_title(f"{speed_np[i] * 3.6:.0f} km/h   steer {steer_np[i]:+.3f}   accel {accel_np[i]:+.1f}", fontsize=9)
    ax.axis("off")
show(fig, "examples.png")

# %% [markdown]
# ## 4. Split into training, checking and test sets
# Whole runs go to one side, so the model is checked on roads and moments it has not seen.
# The checking set picks the best epoch. The test set is used once, at the end, for a fair score.

# %%
STEER_SCALE = 0.1  # the network works with values around -1..1
ACCEL_SCALE = 3.0
SPEED_SCALE = 10.0

episode = state_np[:, COL["episode"]].astype(np.int64)

# A car standing still produces many near-identical images. Keep at most a few per run,
# so one long wait cannot fill the dataset.
MAX_STILL_PER_RUN = 20
keep = np.ones(N, dtype=bool)
still = speed_np < 0.1
for run in np.unique(episode[still]):
    rows = np.flatnonzero(still & (episode == run))
    if len(rows) > MAX_STILL_PER_RUN:
        keep[rng.choice(rows, len(rows) - MAX_STILL_PER_RUN, replace=False)] = False
print(f"dropped {np.sum(~keep):,} repeated standing-still images")

is_val = episode % 6 == 0
is_test = episode % 6 == 3
train_idx = np.flatnonzero(~is_val & ~is_test & keep)
val_idx = np.flatnonzero(is_val & keep)
test_idx = np.flatnonzero(is_test & keep)
print(f"training images: {len(train_idx):,}   checking images: {len(val_idx):,}   test images: {len(test_idx):,}")

# Keep everything on the GPU if it fits; the images stay as bytes to save memory.
store = device if N * H * W * 3 < 0.25 * (torch.cuda.get_device_properties(0).total_memory if device == "cuda" else 0) else "cpu"
images = torch.from_numpy(images_np).to(store)
speed = torch.from_numpy(speed_np / SPEED_SCALE).float().to(store)
target = torch.from_numpy(np.stack([steer_np / STEER_SCALE, accel_np / ACCEL_SCALE], axis=1)).float().to(store)

# Helper answers the model also learns to give, from the image alone (see section 5).
# Lights further than LIGHT_RANGE are too small to read, so they count as "no light".
LIGHT_RANGE = 80.0
LIGHT_NAMES = ["none", "green", "yellow", "red"]
light_np = state_np[:, COL["light"]]
dist_np = state_np[:, COL["light_dist"]]
has_light = (light_np >= 0) & (dist_np < LIGHT_RANGE)
light_class = torch.from_numpy(np.where(has_light, light_np + 1, 0).astype(np.int64)).to(store)
light_dist = torch.from_numpy(np.clip(dist_np, 0, LIGHT_RANGE) / LIGHT_RANGE).float().to(store)

# Most of the time the car drives straight at a steady speed. Show the model steering
# corrections and braking more often, so it does not learn to average them away.
weights = (
    1
    + np.minimum(np.abs(steer_np[train_idx]) / 0.02, 4)
    + np.minimum(np.maximum(-accel_np[train_idx], 0) / 1.5, 4)
)
weights = torch.from_numpy(weights / weights.sum())

# %% [markdown]
# ## 5. The model
# Five convolution layers read the image (the "small" model adds a sixth that squeezes the
# result). Their result is joined with the speed and turned into the two outputs.
#
# During training a small extra head also has to tell, from the image alone, the colour of the
# traffic light ahead, how far it is, and how fast the car is going. Driving papers (Codevilla
# et al. 2019, Cognitive TransFuser 2023) found that such helper tasks make the network look at
# what matters, instead of guessing the brake from the speed. The simulator never uses this head.

# %%
def conv(inp, out, kernel, stride):
    return nn.Sequential(nn.Conv2d(inp, out, kernel, stride, bias=False), nn.BatchNorm2d(out), nn.ReLU(inplace=True))


class Driver(nn.Module):
    def __init__(self, size="big"):
        super().__init__()
        layers = [conv(3, 24, 5, 2), conv(24, 36, 5, 2), conv(36, 48, 3, 2), conv(48, 64, 3, 1), conv(64, 64, 3, 1)]
        if size == "small":
            layers.append(conv(64, 12, 1, 1))  # keeps where things are in the image, with fewer numbers
        self.features = nn.Sequential(*layers)
        with torch.no_grad():
            flat = self.features(torch.zeros(1, 3, H, W)).numel()
        hidden = 128 if size == "big" else 48
        self.speed = nn.Sequential(nn.Linear(1, 16), nn.ReLU(inplace=True))
        self.head = nn.Sequential(
            nn.Dropout(0.2), nn.Linear(flat + 16, hidden), nn.ReLU(inplace=True), nn.Linear(hidden, 64), nn.ReLU(inplace=True), nn.Linear(64, 2),
        )
        # Helper head: 4 light classes, light distance, speed.
        channels = layers[-1][0].out_channels
        self.helper = nn.Sequential(
            nn.AdaptiveAvgPool2d((4, 4)), nn.Flatten(), nn.Linear(channels * 16, 64), nn.ReLU(inplace=True), nn.Linear(64, len(LIGHT_NAMES) + 2),
        )

    def drive(self, f, speed):
        return self.head(torch.cat([f.flatten(1), self.speed(speed)], dim=1))

    def forward(self, image, speed):
        """image: [N, 3, H, W] in 0..1. speed: [N, 1], already divided by SPEED_SCALE.
        Only the driving answer, so the saved model has no helper head in it."""
        return self.drive(self.features(image), speed)

    def forward_all(self, image, speed):
        """The driving answer and the helper answers (light logits, light distance, speed)."""
        f = self.features(image)
        drive = self.drive(f, speed)
        h = self.helper(f)
        return drive, h[:, : len(LIGHT_NAMES)], h[:, -2], h[:, -1]


torch.manual_seed(SEED)
model = Driver(MODEL_SIZE).to(device)
print(f"{MODEL_SIZE} model: {sum(p.numel() for p in model.parameters()):,} parameters")

# %% [markdown]
# ## 6. Train

# %%
def batch_of(idx, augment):
    idx = torch.as_tensor(idx, device=images.device)
    x = images[idx].to(device).permute(0, 3, 1, 2).float() / 255
    if augment:
        # Small changes in brightness, contrast and colour, so the model does not depend on exact shades.
        n = x.shape[0]
        x = x * torch.empty(n, 1, 1, 1, device=device).uniform_(0.8, 1.2)
        mean = x.mean(dim=(1, 2, 3), keepdim=True)
        x = (x - mean) * torch.empty(n, 1, 1, 1, device=device).uniform_(0.8, 1.2) + mean
        x = x * torch.empty(n, 3, 1, 1, device=device).uniform_(0.95, 1.05)
        x = (x + torch.randn_like(x) * 0.02).clamp(0, 1)
    return x, speed[idx].to(device).unsqueeze(1), target[idx].to(device), idx


# How much the helper answers count, next to the driving answer. 0 turns them off.
HELPER_WEIGHT = float(os.environ.get("OCTODRIVE_HELPER", "0.2"))


def losses(x, s, y, idx):
    drive, light_logits, dist, spd = model.forward_all(x, s)
    drive_loss = F.smooth_l1_loss(drive, y, beta=0.2)
    cls = light_class[idx].to(device)
    light_loss = F.cross_entropy(light_logits, cls)
    seen = cls > 0
    dist_loss = F.smooth_l1_loss(dist[seen], light_dist[idx].to(device)[seen], beta=0.05) if seen.any() else drive_loss * 0
    speed_loss = F.smooth_l1_loss(spd, s[:, 0], beta=0.1)
    return drive_loss, light_loss + dist_loss + speed_loss


@torch.no_grad()
def check(which):
    """Answers on a set of images: driving (in real units), light guesses, and the driving loss."""
    model.eval()
    preds, lights, total = [], [], 0.0
    # Checking in pieces of one batch keeps graphics memory use flat. Bigger pieces can push a
    # small card past its memory, after which Windows quietly slows everything down.
    for start in range(0, len(which), BATCH):
        x, s, y, idx = batch_of(which[start : start + BATCH], augment=False)
        drive, light_logits, _, _ = model.forward_all(x, s)
        total += F.smooth_l1_loss(drive, y, beta=0.2, reduction="sum").item()
        preds.append(drive.cpu())
        lights.append(light_logits.argmax(1).cpu())
    pred = torch.cat(preds).numpy() * [STEER_SCALE, ACCEL_SCALE]
    truth = np.stack([steer_np[which], accel_np[which]], axis=1)
    light_ok = (torch.cat(lights).numpy() == light_class[torch.as_tensor(which, device=light_class.device)].cpu().numpy()).mean()
    return pred, truth, light_ok, total / (2 * len(which))


steps_per_epoch = max(1, len(train_idx) // BATCH)
optimizer = torch.optim.AdamW(model.parameters(), lr=LEARNING_RATE, weight_decay=1e-4)
schedule = torch.optim.lr_scheduler.OneCycleLR(optimizer, LEARNING_RATE, total_steps=EPOCHS * steps_per_epoch)
history = []
best = (float("inf"), 0, None)  # checking loss, epoch, weights
started = time.time()

for epoch in range(1, EPOCHS + 1):
    model.train()
    picks = torch.multinomial(weights, steps_per_epoch * BATCH, replacement=True).numpy()
    total = 0.0
    for step in range(steps_per_epoch):
        drive_loss, helper_loss = losses(*batch_of(train_idx[picks[step * BATCH : (step + 1) * BATCH]], augment=True))
        loss = drive_loss + HELPER_WEIGHT * helper_loss
        optimizer.zero_grad(set_to_none=True)
        loss.backward()
        optimizer.step()
        schedule.step()
        total += drive_loss.item()
    pred, truth, light_ok, val_loss = check(val_idx)
    steer_err, accel_err = np.abs(pred - truth).mean(axis=0)
    history.append((total / steps_per_epoch, steer_err, accel_err))
    mark = ""
    if val_loss < best[0]:
        best = (val_loss, epoch, copy.deepcopy(model.state_dict()))
        mark = "  <- best so far"
    print(
        f"epoch {epoch:2d}/{EPOCHS}  training loss {total / steps_per_epoch:.4f}  "
        f"steering error {steer_err:.4f} rad  acceleration error {accel_err:.3f} m/s2  "
        f"light {light_ok:.0%}  ({time.time() - started:.0f} s){mark}"
    )

# Keep the epoch that did best on the checking set, not simply the last one: after a while the
# model starts to memorise the training images and gets worse on new ones.
model.load_state_dict(best[2])
print(f"Using the model from epoch {best[1]}.")

# %% [markdown]
# ## 7. How good is it?
# The two charts compare the model's answers with the teacher's on the test images, which played
# no part in training or in picking the epoch. Points on the diagonal line are perfect answers.
# The table checks that it brakes for red lights.

# %%
pred, truth, light_ok, _ = check(test_idx)
steer_err, accel_err = np.abs(pred - truth).mean(axis=0)
print(f"Test set: steering error {steer_err:.4f} rad   acceleration error {accel_err:.3f} m/s2   light colour right {light_ok:.0%}")
fig, axes = plt.subplots(1, 3, figsize=(16, 4.2))
axes[0].plot([h[0] for h in history])
axes[0].set(title="Training loss", xlabel="epoch")
for ax, k, name, unit in [(axes[1], 0, "Steering", "rad"), (axes[2], 1, "Acceleration", "m/s2")]:
    lo, hi = truth[:, k].min(), truth[:, k].max()
    ax.scatter(truth[:, k], pred[:, k], s=2, alpha=0.3)
    ax.plot([lo, hi], [lo, hi], color="black", linewidth=1)
    ax.set(title=f"{name}: model against teacher", xlabel=f"teacher ({unit})", ylabel=f"model ({unit})")
show(fig, "results.png")

test_state = state_np[test_idx]
moving = test_state[:, COL["speed"]] > 3
close = (test_state[:, COL["light_dist"]] > 0) & (test_state[:, COL["light_dist"]] < 25)
print("Average acceleration when moving and less than 25 m from a traffic light:")
for code, name in [(2, "red"), (0, "green")]:
    rows = moving & close & (test_state[:, COL["light"]] == code)
    if rows.any():
        print(f"  {name:5s} light  teacher {truth[rows, 1].mean():+.2f}  model {pred[rows, 1].mean():+.2f} m/s2  ({rows.sum()} images)")

# %% [markdown]
# ## 8. Save the model for the simulator
# The saved file takes the raw image (values 0 to 255) and the speed in m/s, and gives back
# the steering angle in radians and the acceleration in m/s2.

# %%
try:
    import onnx  # noqa: F401
except ImportError:
    subprocess.check_call([sys.executable, "-m", "pip", "install", "-q", "onnx"])


class ForSimulator(nn.Module):
    def __init__(self, driver):
        super().__init__()
        self.driver = driver
        self.register_buffer("scale", torch.tensor([STEER_SCALE, ACCEL_SCALE]))

    def forward(self, image, speed):
        x = image.permute(0, 3, 1, 2) / 255
        return self.driver(x, speed / SPEED_SCALE) * self.scale


# Export a copy: .cpu() moves a model in place, which would break later cells that use `model` on the GPU.
export = ForSimulator(copy.deepcopy(model)).cpu().eval()
example = (torch.zeros(1, H, W, 3), torch.zeros(1, 1))
model_path = os.path.join(OUT_DIR, "driver.onnx" if MODEL_SIZE == "big" else f"driver-{MODEL_SIZE}.onnx")
options = dict(
    input_names=["image", "speed"],
    output_names=["control"],
    dynamic_axes={"image": {0: "batch"}, "speed": {0: "batch"}, "control": {0: "batch"}},
    opset_version=17,
)
try:
    torch.onnx.export(export, example, model_path, dynamo=False, **options)
except TypeError:  # older PyTorch has no `dynamo` option
    torch.onnx.export(export, example, model_path, **options)
print(f"Saved {model_path} ({os.path.getsize(model_path) / 1e6:.1f} MB)")

# %%
if IN_COLAB:
    from google.colab import files as colab_files

    colab_files.download(model_path)
