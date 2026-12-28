"""Teaches the planner model (unity/Assets/OctoDrive/Scripts/Planner.cs): a small network that is given what the
car observes as 81 numbers and answers with the wheel and the pedal, as the autopilot did in the recordings.

    python train/train_planner.py --data "data/planner/r0_*.bin" --out train/planner/planner.bytes

The recordings come from tools/headless (PLAN=record, PLAN=drive); numpy is all it needs, a minute on a laptop.
"""
import argparse, glob, json, struct, sys, time
import numpy as np

N = 81            # numbers in (Scene.N)
MID_N = 78        # in recordings from before the last three, a car from the side (--old_side)
OLD_N = 74        # and from before the four before those (--old_stops)
ROW = N + 3       # then the autopilot's wheel and pedal, and who drove (0 autopilot, 1 model, 2 during a takeover)
STEER_K, ACCEL_K = 4.0, 0.25   # both answers brought to about the size of one


HALF, STOP_DIST, CAR_HALF_L = 7.0, 13.8, 2.47  # SimCore.cs: World


def told_now(rows):
    """Rows of older recordings that miss what inputs 74-77 tell now, where it matters: near the end of the inner lane
    before the roundabout (they do not say which lane), and near a standing vehicle (nor whether it will move off; one
    that will not is stopped for 6 m short)."""
    v = rows[:, 5] * 10
    straight = rows[:, 7] < 0.5

    def matters(d):
        d = np.maximum(d, 0)
        return (v * v / (2 * np.maximum(d - 1.5, 0.05)) > 0.6) | (d < 3)

    to_round, ahead = rows[:, 23] * 60, rows[:, 10] * 40 + 1 - CAR_HALF_L
    lane_end = (to_round > HALF + 3) & (to_round < 119) & matters(to_round - (STOP_DIST + 12) - CAR_HALF_L)
    standing = (rows[:, 11] < 0.02) & (rows[:, 10] < 1.4) & (ahead < 40) & matters(ahead - 6)
    return straight & (lane_end | standing)


def load(patterns, old=(), old_cross=(), old_stops=(), old_side=(), old_short=()):
    files = sorted(f for p in patterns for f in glob.glob(p))
    if not files:
        sys.exit(f"no recordings match {patterns}")
    before = {f for p in old for f in glob.glob(p)}
    # (Whole rows only: a recording still being written ends in part of one.)
    narrow = {f for p in old_stops for f in glob.glob(p)}
    middle = {f for p in old_side for f in glob.glob(p)} - narrow

    def read(f):
        had = OLD_N if f in narrow else MID_N if f in middle else N
        wide = had + 3
        a = np.fromfile(f, dtype="<f4"); a = a[: len(a) // wide * wide].reshape(-1, wide)
        if had == N: return a
        # No lane's end, nothing standing; nobody from the side.
        none = np.array([2, 0, 0, 2, 2, 2, 0], a.dtype)[had - OLD_N:]
        return np.concatenate([a[:, :had], np.tile(none, (len(a), 1)), a[:, had:]], 1)

    rows = [read(f) for f in files]
    # Recordings from when the car was taken for 4.50 m long, not 4.94: how far the car or person ahead is (inputs 10, 13
    # and 14) is measured from its middle, and how hard it brakes goes by its nose, now 22 cm further on. The same gap in
    # front of the nose is 22 cm more from the middle. (What is measured from the nose already means the same.)
    short = {f for p in old_short for f in glob.glob(p)}
    for i, f in enumerate(files):
        if f in short:
            for k, size, most in ((10, 40, 60), (13, 30, 60), (14, 30, 60)):
                near = rows[i][:, k] * size < most - 0.01
                rows[i][near, k] = np.minimum(rows[i][near, k] + 0.22 / size, most / size)
    # Recordings from before the autopilot followed what is on its path while in a turn: their rows in a turn with a
    # car within 28 m ahead carry its old answer (drive on), so they are left out.
    dropped = crossed = 0
    for i, f in enumerate(files):
        if f in before:
            stale = (rows[i][:, 7] > 0.5) & (rows[i][:, 10] < 0.7)
            dropped += int(stale.sum()); rows[i] = rows[i][~stale]
    # And from before "someone on the turn's crossing" was measured to where the autopilot stops for them (inputs 51 and
    # 54): in a turn, far from the crossing and right at it were the same numbers.
    for f in {f for p in old_cross for f in glob.glob(p)} & set(files):
        i = files.index(f); stale = (rows[i][:, 7] > 0.5) & (rows[i][:, 26] > 0)
        crossed += int(stale.sum()); rows[i] = rows[i][~stale]
    untold = hard = 0
    for f in {f for p in old_stops for f in glob.glob(p)} & set(files):
        i = files.index(f); stale = told_now(rows[i]) & (rows[i][:, N + 2] < 2.5)
        untold += int(stale.sum()); hard += int((rows[i][stale, N + 1] < -4).sum()); rows[i] = rows[i][~stale]
    if untold: print(f"left out {untold} rows ({hard} of them hard braking) that do not say whether to stop short: the lane's end, a standing vehicle")
    if crossed: print(f"left out {crossed} rows with the old measure of the turn's crossing")
    if dropped: print(f"left out {dropped} rows the autopilot would now answer differently (in a turn, a car ahead)")
    rows = np.concatenate(rows)
    # In a turn, someone right ahead on its way, and the autopilot drives on: it did, once past the place where it stops
    # for the crossing the turn ends over (its look for people ended with the curve, just short of that crossing). It
    # stops for them now, so newer recordings have no such rows.
    ahead = rows[:, 13] * 30
    onto = (rows[:, 7] > 0.5) & (ahead > CAR_HALF_L) & (ahead < 5.5) & (rows[:, N + 1] > -0.5) & (rows[:, N + 2] < 2.5)
    if onto.any(): print(f"left out {int(onto.sum())} rows of driving on at someone in a turn")
    rows = rows[~onto]
    # Over the turn's pace while in the turn (input 43): 0 there in recordings from before Planner.cs worked it out.
    # The same sum from the same row, so newer recordings come out as they are.
    turn = rows[:, 7] > 0.5
    pace = np.where(rows[:, 26] > 0, 2.0, np.where(rows[:, 8] > 0, 4.0, 6.0))
    rows[turn, 43] = np.clip((rows[turn, 5] * 10 - pace[turn]) / 5, -2, 2)
    return rows, files


def forward(params, x):
    acts = [x]
    for i, (w, b) in enumerate(params):
        x = x @ w + b
        if i < len(params) - 1:
            x = np.maximum(x, 0)
        acts.append(x)
    return acts


def answer(out):
    """The wheel, and the pedal as the least of the pedal heads (and which head that was)."""
    least = out[:, 1:].argmin(1)
    return np.stack([out[:, 0], out[np.arange(len(out)), 1 + least]], 1), least


def train(x, y, weight, hidden, epochs, seed, careful=3.0, heads=8, lr=2e-3, batch=256, log=print):
    rng = np.random.default_rng(seed)
    sizes = [x.shape[1]] + hidden + [1 + heads]
    params = [(rng.normal(0, np.sqrt(2 / a), (a, b)).astype(np.float32), np.zeros(b, np.float32)) for a, b in zip(sizes, sizes[1:])]
    params[-1][1][1:] = 0.6   # every pedal head starts at "go": a head speaks up only once it has learnt a reason to hold back
    m = [(np.zeros_like(w), np.zeros_like(b)) for w, b in params]
    v = [(np.zeros_like(w), np.zeros_like(b)) for w, b in params]
    step = 0
    for epoch in range(epochs):
        order = rng.permutation(len(x))
        rate = lr * 0.5 * (1 + np.cos(np.pi * epoch / epochs))
        total = 0.0
        for at in range(0, len(x), batch):
            idx = order[at:at + batch]
            acts = forward(params, x[idx])
            both, least = answer(acts[-1])
            err = both - y[idx]
            # Huber: small misses squared, large ones (a hard brake missed) straight. On the pedal a miss towards
            # going (more than the autopilot while it is braking) counts `careful` times one towards braking:
            # the model then begins to brake a little before the autopilot rather than a little after.
            w = np.repeat(weight[idx, None], 2, 1)
            w[:, 1] *= np.where((err[:, 1] > 0) & (y[idx, 1] < -0.1), careful, 1.0)
            ge = np.clip(err, -1, 1) * w / len(idx)
            g = np.zeros_like(acts[-1]); g[:, 0] = ge[:, 0]; g[np.arange(len(idx)), 1 + least] = ge[:, 1]
            total += float((np.where(np.abs(err) < 1, 0.5 * err * err, np.abs(err) - 0.5) * w).sum())
            step += 1
            for i in reversed(range(len(params))):
                w, b = params[i]
                gw, gb = acts[i].T @ g, g.sum(0)
                if i > 0:
                    g = (g @ w.T) * (acts[i] > 0)
                for k, (p, grad) in enumerate(((w, gw), (b, gb))):
                    m[i][k][...] = 0.9 * m[i][k] + 0.1 * grad
                    v[i][k][...] = 0.999 * v[i][k] + 0.001 * grad * grad
                    p -= rate * (m[i][k] / (1 - 0.9 ** step)) / (np.sqrt(v[i][k] / (1 - 0.999 ** step)) + 1e-8)
        if epoch % 10 == 9 or epoch == epochs - 1:
            log(f"  epoch {epoch + 1}: loss {total / len(x):.4f}")
    return params


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", nargs="+", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--hidden", type=int, nargs="+", default=[128, 128])
    ap.add_argument("--epochs", type=int, default=120)
    ap.add_argument("--seed", type=int, default=1)
    ap.add_argument("--heads", type=int, default=8, help="pedal answers; the least of them is the pedal")
    ap.add_argument("--careful", type=float, default=3.0, help="how many times a missed braking counts for one braked too much")
    ap.add_argument("--rare", type=float, default=6.0, help="extra weight of the rows of rare, safety-critical inputs")
    ap.add_argument("--starts", type=float, default=6.0, help="extra weight of the rows where the car stands and the autopilot sets off")
    ap.add_argument("--hard", type=float, default=0.0, help="extra weight of the rows where the autopilot brakes harder than 4 m/s2 (1 in 90)")
    ap.add_argument("--old", nargs="*", default=[], help="recordings from before the autopilot followed a car ahead in a turn")
    ap.add_argument("--old_cross", nargs="*", default=[], help="recordings from before inputs 51 and 54 were measured to where the autopilot stops in a turn")
    ap.add_argument("--old_side", nargs="*", default=[], help="recordings with 78 numbers a row: from before inputs 78-80 told of a car coming from the side")
    ap.add_argument("--old_stops", nargs="*", default=[], help="recordings with 74 numbers a row: from before inputs 74-77 told of the lane's end before the roundabout and of a standing vehicle")
    ap.add_argument("--old_short", nargs="*", default=[], help="recordings from when the car was taken for 4.50 m long, not 4.94")
    ap.add_argument("--without", default="", help="inputs the model is not given, as 21,24-26 (how much of its driving is the autopilot's own judgement handed to it?)")
    a = ap.parse_args()
    t0 = time.time()
    rows, files = load(a.data, a.old, a.old_cross, a.old_stops, a.old_side, a.old_short)
    # Rows in the parts a model is not taught (sirens, DUR, YOL VER, the roundabout: who = 3) are left out: the
    # autopilot acts there on what the model is not shown, and "standing at a red line, go" taught it to do so at lights.
    rows = rows[rows[:, N + 2] < 2.5]
    x, steer, accel, who = rows[:, :N], rows[:, N], rows[:, N + 1], rows[:, N + 2]
    y = np.stack([steer * STEER_K, accel * ACCEL_K], 1).astype(np.float32)
    # Braking and turning are a small share of the rows and most of what matters
    # (And moving off: one row in 35 of those where the car stands is the autopilot setting off, and a model that
    # stays put there stands for good: `--starts` times the weight.)
    # (And the rows of what seldom happens and must not be got wrong: its nose over a red light's line, its own
    # sweep about to meet something, a yellow too late to stop for: `--rare` times the weight.)
    # (And the one coming the other way during a left turn: inputs 78 to 80 are given in a turn from round 13 on.)
    across = (x[:, 7] > 0.5) & (x[:, 78] < 2)
    rare = (x[:, 63] > 0.5) | (x[:, 69:73].max(1) > 0.01) | (x[:, 73] > 0.5) | across
    weight = (1 + 2 * (accel < -1) + 1 * (np.abs(steer) > 0.05) + a.starts * ((x[:, 5] < 0.05) & (accel > 0.5)) + a.rare * rare + a.hard * (accel < -4)).astype(np.float32)
    for part in filter(None, a.without.split(",")):   # (always 0, so with no weight in the file: see std below)
        first, _, last = part.partition("-"); x[:, int(first): int(last or first) + 1] = 0
    # Held back to measure on: every tenth block of 50 rows (10 s of driving), so not neighbours of taught rows
    held = (np.arange(len(x)) // 50) % 10 == 9
    mean, std = x[~held].mean(0), x[~held].std(0) + 1e-3
    std[std < 2e-3] = 1e6   # an input that never changes in the rows taught says nothing: it is not to count when it does change
    xn = ((x - mean) / std).astype(np.float32)
    print(f"{len(x)} rows from {len(files)} files ({int((who > 0).sum())} with the model driving), {int(held.sum())} held back")
    params = train(xn[~held], y[~held], weight[~held], a.hidden, a.epochs, a.seed, a.careful, a.heads)
    out, _ = answer(forward(params, xn[held])[-1])
    ps, pa = out[:, 0] / STEER_K, out[:, 1] / ACCEL_K
    hs, ha = steer[held], accel[held]
    braking = ha < -1.5
    # Standing: does it set off when the autopilot does, and does it set off while the autopilot waits? (Weighting
    # the first up can buy it with the second; both are written each round.)
    stand = x[held][:, 5] < 0.05
    goes, waits = stand & (ha > 0.5), stand & (ha < -0.5)
    report = {
        "rows": int(len(x)), "files": len(files), "model_rows": int((who > 0).sum()),
        "steer_miss": float(np.abs(ps - hs).mean()), "accel_miss": float(np.abs(pa - ha).mean()),
        "hard_brakes": int((ha < -4).sum()), "hard_miss": float((pa - ha)[ha < -4].mean()) if (ha < -4).any() else 0.0,   # m/s2 it braked too little by, where 4 or more was asked
        "brakes": int(braking.sum()), "brakes_caught": float((pa[braking] < ha[braking] + 1.5).mean()) if braking.any() else 1.0,
        "starts": int(goes.sum()), "starts_made": float((pa[goes] > 0.5).mean()) if goes.any() else 1.0,
        "waits": int(waits.sum()), "false_starts": float((pa[waits] > 0.5).mean()) if waits.any() else 0.0,
        # Rows taught in which each on-or-off input of the rare kind is on: under 200, it has hardly been taught.
        "rare_rows": {str(i): int((x[~held][:, i] > 0.01).sum()) for i in (63, 69, 70, 71, 72, 73)} | {"78-80 in a turn": int(across[~held].sum())},
        "seconds": round(time.time() - t0, 1),
    }
    few = [i for i, n in report["rare_rows"].items() if n < 200]
    if few: print("WARNING: hardly taught (under 200 rows with it on): inputs " + ", ".join(few))
    print(f"on the rows held back: wheel off by {report['steer_miss']:.4f} rad, pedal by {report['accel_miss']:.2f} m/s2; "
          f"of {report['brakes']} brakings {100 * report['brakes_caught']:.0f}% braked within 1.5 m/s2 of the autopilot; "
          f"standing, it set off with the autopilot in {100 * report['starts_made']:.0f}% of {report['starts']} rows and while the autopilot waited in {100 * report['false_starts']:.1f}% of {report['waits']}")
    # The file: inputs brought to size inside the first layer, answers back to radians and m/s2/4 inside the last
    w0, b0 = params[0]
    layers = [(w0 / std[:, None], b0 - (mean / std) @ w0)] + [(w.copy(), b.copy()) for w, b in params[1:]]
    wl, bl = layers[-1]
    wl[:, 0] /= STEER_K; bl[0] /= STEER_K
    wl[:, 1:] /= ACCEL_K * 4.0; bl[1:] /= ACCEL_K * 4.0   # PlannerNet takes the least pedal head and multiplies it by 4
    with open(a.out, "wb") as f:
        f.write(b"OPL1" + struct.pack("<i", len(layers)))
        for w, b in layers:
            f.write(struct.pack("<ii", w.shape[0], w.shape[1]))
            f.write(np.ascontiguousarray(w.T, dtype="<f4").tobytes())   # by row: one output's weights together
            f.write(b.astype("<f4").tobytes())
    with open(a.out + ".json", "w") as f:
        json.dump(report, f, indent=1)
    print(f"wrote {a.out} ({report['seconds']} s)")


if __name__ == "__main__":
    main()
