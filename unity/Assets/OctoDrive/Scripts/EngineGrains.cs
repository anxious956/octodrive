// A real engine's sound, recorded once from idle and pulling up through the gears, played back at any rpm.
// Every 30 ms a new 60 ms grain starts, taken from the part of the recording nearest the wanted rpm and load,
// lined up with the grain before it (WSOLA: the firing pulses run on without a seam) and resampled the rest of
// the way to the exact rpm. Grains overlap by half under a Hann window, which sums to one. Plain C#, so it runs
// in Unity and in the test outside it alike. Made by Tools/engine_sound.py.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace OctoDrive
{
    public sealed class EngineGrains
    {
        readonly float[] src;
        readonly float srcRate, fs;
        readonly int[] at, partStart, partEnd;
        readonly float[] fRpm, fGain;
        readonly bool[] fLoad;
        readonly int len, hop;
        readonly float[] win, refBuf;
        const int REF_STEP = 12;

        struct Grain { public double pos, step; public int n; public float gain; }
        readonly Grain[] grains = new Grain[3];
        int untilNext, lastPart = -1;
        double lastStart, lastStep;
        uint seed = 0x6A09E667u;

        public float MinRpm { get; }
        public float MaxRpm { get; }
        /// <summary>Whether the grain just started came from the idle part of the recording.</summary>
        public bool Idling { get; private set; } = true;

        /// <summary>The recording in `dir` (engine.wav and engine.txt), or null when it isn't there.</summary>
        public static EngineGrains Load(string dir, float outputRate)
        {
            string wav = Path.Combine(dir, "engine.wav"), txt = Path.Combine(dir, "engine.txt");
            if (!File.Exists(wav) || !File.Exists(txt)) return null;
            var data = ReadWav(wav, out int rate);
            if (data == null) return null;
            var at = new List<int>(); var rpm = new List<float>(); var load = new List<bool>(); var gain = new List<float>();
            foreach (var line in File.ReadAllLines(txt))
            {
                var p = line.Split(' ');
                if (p.Length < 3) continue;
                at.Add(int.Parse(p[0], CultureInfo.InvariantCulture));
                rpm.Add(float.Parse(p[1], CultureInfo.InvariantCulture));
                load.Add(p[2] == "1");
                gain.Add(p.Length > 3 ? float.Parse(p[3], CultureInfo.InvariantCulture) : 1f);
            }
            return at.Count < 4 ? null : new EngineGrains(data, rate, at.ToArray(), rpm.ToArray(), load.ToArray(), gain.ToArray(), outputRate);
        }

        EngineGrains(float[] samples, int rate, int[] frameAt, float[] rpm, bool[] load, float[] gain, float outputRate)
        {
            src = samples; srcRate = rate; fs = outputRate;
            at = frameAt; fRpm = rpm; fLoad = load; fGain = gain;
            len = (int)(0.06f * fs) & ~1; hop = len / 2;
            win = new float[len];
            for (int n = 0; n < len; n++) { float s = MathF.Sin(MathF.PI * n / len); win[n] = s * s; }
            refBuf = new float[hop / REF_STEP + 1];
            for (int i = 0; i < grains.Length; i++) grains[i].n = len;
            // The recording is in parts (idle, first gear, second gear), each a run of 10 ms frames: a grain
            // must stay inside the part it starts in.
            int frameHop = at[1] - at[0];
            partStart = new int[at.Length]; partEnd = new int[at.Length];
            int first = 0;
            for (int i = 1; i <= at.Length; i++)
            {
                if (i < at.Length && at[i] - at[i - 1] == frameHop) continue;
                for (int k = first; k < i; k++) { partStart[k] = at[first]; partEnd[k] = Math.Min(src.Length, at[i - 1] + frameHop); }
                first = i;
            }
            float lo = float.MaxValue, hi = 0f;
            foreach (float r in fRpm) { lo = MathF.Min(lo, r); hi = MathF.Max(hi, r); }
            MinRpm = lo; MaxRpm = hi;
        }

        /// <summary>The next output sample for an engine turning at `rpm` under `load` (0 shut .. 1 flat out).</summary>
        public float Next(float rpm, float load)
        {
            if (--untilNext < 0) { Start(rpm, load); untilNext = hop - 1; }
            float y = 0f;
            for (int i = 0; i < grains.Length; i++)
            {
                ref var g = ref grains[i];
                if (g.n >= len) continue;
                y += win[g.n] * g.gain * Read(g.pos);
                g.pos += g.step; g.n++;
            }
            return y;
        }

        void Start(float rpm, float load)
        {
            bool wantLoad = load > 0.12f || rpm > 1050f;
            // Where the last grain's reading goes on to: staying near it keeps the sound running as recorded.
            double cont = lastPart >= 0 ? lastStart + hop * lastStep : -1.0;
            int best = -1; float bestCost = float.MaxValue;
            for (int i = 0; i < at.Length; i++)
            {
                float c = MathF.Abs(MathF.Log(fRpm[i] / rpm)) * 10f;
                if (fLoad[i] != wantLoad) c += 1.5f;
                if (cont >= 0.0) c += (float)(Math.Abs(at[i] - cont) / srcRate) * 0.6f;
                c += Rand() * 0.06f; // a little variety, so a held rpm doesn't loop one grain
                if (c < bestCost) { bestCost = c; best = i; }
            }
            Idling = !fLoad[best];
            double ratio = Math.Clamp(rpm / fRpm[best], 0.5, 2.4);
            double step = ratio * srcRate / fs;
            double reach = len * step + 4;
            double lo = partStart[best] + 0.015 * srcRate, hi = partEnd[best] - 0.015 * srcRate - reach;
            if (hi < lo) hi = lo;
            double s;
            bool samePart = lastPart >= 0 && partStart[best] == partStart[lastPart];
            double period = srcRate * 15.0 / fRpm[best]; // one firing, in recorded samples
            if (samePart && Math.Abs(cont - at[best]) < period * 2 && cont >= lo && cont <= hi) s = cont;
            else s = Align(Math.Clamp(at[best], lo, hi), step, period, lo, hi);
            for (int i = 0; i < grains.Length; i++)
            {
                if (grains[i].n < len) continue;
                grains[i].pos = s; grains[i].step = step; grains[i].n = 0; grains[i].gain = fGain[best];
                break;
            }
            lastStart = s; lastStep = step; lastPart = best;
        }

        /// <summary>The start within a firing of `around` whose sound best continues what the last grain plays
        /// next (the highest correlation), so the two overlap in step.</summary>
        double Align(double around, double step, double period, double lo, double hi)
        {
            if (lastPart < 0) return around;
            int m = 0;
            for (int n = 0; n < hop; n += REF_STEP) refBuf[m++] = Read(lastStart + (hop + n) * lastStep);
            double best = around; float bestScore = float.MinValue;
            // Half a firing either way covers every phase of it.
            for (double d = -period / 2; d <= period / 2; d += 3.0)
            {
                double s = around + d;
                if (s < lo || s > hi) continue;
                float dot = 0f, e = 1e-9f;
                int k = 0;
                for (int n = 0; n < hop; n += REF_STEP)
                {
                    float v = Read(s + n * step);
                    dot += v * refBuf[k++]; e += v * v;
                }
                float score = dot / MathF.Sqrt(e);
                if (score > bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        /// <summary>The recording between samples (cubic Hermite).</summary>
        float Read(double pos)
        {
            int i = (int)pos;
            if (i < 1 || i + 2 >= src.Length) return 0f;
            float t = (float)(pos - i);
            float y0 = src[i - 1], y1 = src[i], y2 = src[i + 1], y3 = src[i + 2];
            float c1 = 0.5f * (y2 - y0), c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3, c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
            return ((c3 * t + c2) * t + c1) * t + y1;
        }

        float Rand()
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            return (seed & 0xFFFFFF) / (float)0x1000000;
        }

        /// <summary>A 16-bit PCM WAV file as mono samples, or null if it is something else.</summary>
        static float[] ReadWav(string path, out int rate)
        {
            rate = 0;
            var b = File.ReadAllBytes(path);
            if (b.Length < 44 || b[0] != 'R' || b[8] != 'W') return null;
            int channels = 1, bits = 16, p = 12;
            while (p + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, p, 4);
                int size = BitConverter.ToInt32(b, p + 4);
                if (id == "fmt ")
                {
                    channels = BitConverter.ToInt16(b, p + 10);
                    rate = BitConverter.ToInt32(b, p + 12);
                    bits = BitConverter.ToInt16(b, p + 22);
                }
                else if (id == "data")
                {
                    if (bits != 16 || channels < 1) return null;
                    int frames = Math.Min(size, b.Length - p - 8) / (2 * channels);
                    var x = new float[frames];
                    for (int f = 0; f < frames; f++)
                    {
                        float sum = 0f;
                        for (int c = 0; c < channels; c++) sum += BitConverter.ToInt16(b, p + 8 + (f * channels + c) * 2);
                        x[f] = sum / channels / 32768f;
                    }
                    return x;
                }
                p += 8 + size + (size & 1);
            }
            return null;
        }
    }
}
