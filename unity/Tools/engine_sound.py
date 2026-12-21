"""Prepares the recorded engine for the car's sound (CarSynth's grain engine).

Source: "Car Engine: Maserati GranTurismo Switch to Sport Mode and Launch" by myeclecticself on Freesound,
https://freesound.org/people/myeclecticself/sounds/585215/ , CC0 (public domain). Its public preview (no login).

Writes Assets/Sounds/Engine/engine.wav (mono, 16 bit, 48 kHz) and engine.txt (one line a 10 ms frame: the
sample it starts at, the engine speed there in rpm, 0 for idle or 1 for pulling under load, and the gain that
brings it to one loudness: the car drives away from the microphone, so second gear was 8 dB down). The sounds
folder is git-ignored: run this once on a new checkout (python -P Tools/engine_sound.py from unity/).
"""
import json, os, sys, subprocess, urllib.request
import numpy as np, scipy.io.wavfile as wavfile, scipy.signal as ss

URL = "https://cdn.freesound.org/previews/585/585215_1252192-hq.mp3"
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "Assets", "Sounds", "Engine")
SR = 48000
# Stretches of the recording to use, in seconds, with their load: the sport-mode idle, and the launch pulling
# through first gear and on in second (the shift between them, revs falling under a torque cut, is left out).
PARTS = [(5.25, 7.9, 0), (8.12, 9.55, 1), (10.12, 12.1, 1)]


def load(ffmpeg):
    mp3 = os.path.join(OUT, "source.mp3")
    if not os.path.exists(mp3):
        req = urllib.request.Request(URL, headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(req) as r, open(mp3, "wb") as f:
            f.write(r.read())
    raw = subprocess.run([ffmpeg, "-v", "error", "-i", mp3, "-ac", "1", "-ar", str(SR), "-f", "s16le", "-"],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.int16).astype(float) / 32768


def denoise(x):
    """Takes the hiss and the street out from under the engine: the steady background in each frequency band
    (its quietest tenth over the whole recording, when the engine's notes are elsewhere) is subtracted twice over,
    down to a floor of -24 dB, with the gains smoothed in time and frequency so nothing warbles."""
    N, hop = 2048, 512
    f, t, X = ss.stft(x, SR, nperseg=N, noverlap=N - hop)
    mag = np.abs(X)
    noise = np.percentile(mag, 10, axis=1, keepdims=True)
    # Gentler at the bottom, where the engine's own notes are strong and steady.
    over = np.where(f[:, None] < 250, 1.2, 2.2)
    gain = np.clip(1 - over * noise / (mag + 1e-12), 0.063, 1.0)
    gain = ss.convolve2d(gain, np.ones((3, 3)) / 9, mode="same", boundary="symm")
    _, y = ss.istft(X * gain, SR, nperseg=N, noverlap=N - hop)
    return y[:len(x)]


def track(x):
    """The firing frequency (Hz) every 10 ms: the strongest harmonic series, kept smooth (Viterbi)."""
    N, hop = 8192, SR // 100
    fr = np.fft.rfftfreq(N, 1 / SR); win = np.hanning(N)
    cands = np.arange(35, 460, 0.5)
    F = []
    for i in range(0, len(x), hop):
        seg = x[max(0, i - N // 2): i + N // 2]
        seg = np.pad(seg, (0, N - len(seg)))
        L = np.log(np.abs(np.fft.rfft(seg * win)) + 1e-6)
        F.append(sum(np.interp(cands * k, fr, L) * (1.0 if k < 4 else 0.6) for k in range(1, 7)))
    F = np.array(F); n, M = F.shape
    cost = -F[0]; back = np.zeros((n, M), int)
    for t in range(1, n):
        best = np.empty(M); arg = np.empty(M, int)
        for j in range(M):
            lo, hi = max(0, j - 30), min(M, j + 31)
            c = cost[lo:hi] + 30 * np.abs(np.log(cands[lo:hi] / cands[j]))
            k = np.argmin(c); best[j] = c[k]; arg[j] = lo + k
        cost = best - F[t]; back[t] = arg
    path = np.zeros(n, int); path[-1] = np.argmin(cost)
    for t in range(n - 1, 0, -1): path[t - 1] = back[t][path[t]]
    return cands[path]


def main():
    ffmpeg = sys.argv[1] if len(sys.argv) > 1 else "ffmpeg"
    os.makedirs(OUT, exist_ok=True)
    x = load(ffmpeg)
    # A steady 85 Hz hum under the whole recording (not the engine: it holds still as the revs climb).
    b, a = ss.iirnotch(85.0, 25, SR); x = ss.filtfilt(b, a, x)
    b, a = ss.butter(2, 28, "highpass", fs=SR); x = ss.filtfilt(b, a, x)
    x = denoise(x)
    f0 = track(x)
    hop = SR // 100
    out, rows = [], []
    for t0, t1, load_ in PARTS:
        i0, i1 = int(t0 * SR), int(t1 * SR)
        seg = x[i0:i1].copy()
        fade = int(0.01 * SR); seg[:fade] *= np.linspace(0, 1, fade); seg[-fade:] *= np.linspace(1, 0, fade)
        base = sum(len(s) for s in out)
        for i in range(i0, i1 - hop, hop):
            # V8: four firings a turn of the crank, so rpm = firing frequency x 15.
            rows.append((base + i - i0, float(f0[i // hop]) * 15.0, load_))
        out.append(seg)
    y = np.concatenate(out)
    y = y / np.max(np.abs(y)) * 0.9
    # Each frame's loudness over 120 ms; the gain to bring it to the loudest part's level.
    k = int(0.12 * SR)
    power = np.convolve(y * y, np.ones(k) / k, mode="same")
    rms = np.sqrt(np.array([power[min(len(y) - 1, s + hop // 2)] for s, _, _ in rows]) + 1e-9)
    gains = np.clip(np.percentile(rms, 90) / rms, 0.5, 2.0)  # not more: lifting a quiet part lifts its hiss too
    rows = [(s, r, l, g) for (s, r, l), g in zip(rows, gains)]
    wavfile.write(os.path.join(OUT, "engine.wav"), SR, (y * 32767).astype(np.int16))
    with open(os.path.join(OUT, "engine.txt"), "w") as f:
        for s, r, l, g in rows: f.write(f"{s} {r:.0f} {l} {g:.3f}\n")
    rp = [r for _, r, _, _ in rows]
    print(f"engine.wav {len(y) / SR:.2f} s, {len(rows)} frames, rpm {min(rp):.0f}-{max(rp):.0f}")


if __name__ == "__main__":
    main()
