// The car's sounds, made in code sample by sample: a twin-turbo V8 with the burble of a
// cross-plane crank, a nine-speed automatic that shifts by load and blips its downshifts, the turbos, pops on
// the overrun, the tyres rolling, hissing in the wet and squealing, the wind, rain on the roof, the indicator
// relay and the horn. With a recording of a real V8 (EngineGrains) the engine itself is that, played at the
// car's rpm, and the code adds the pops, the turbos and everything else. Plain C# without UnityEngine, so it can
// also be run and listened to outside Unity.
using System;

namespace OctoDrive
{
    public sealed class CarSynth
    {
        // Inputs, written by the game, read on the audio thread.
        /// <summary>m/s, negative backing up.</summary>
        public volatile float speed;
        /// <summary>m/s², the car's acceleration along its heading.</summary>
        public volatile float accel;
        /// <summary>Front wheel angle in radians, positive to the left.</summary>
        public volatile float steer;
        /// <summary>0 dry .. 1 pouring.</summary>
        public volatile float rain;
        /// <summary>+1 left, -1 right, 0 off.</summary>
        public volatile int indicator;
        public volatile bool horn;
        public volatile float volume = 0.8f;

        /// <summary>The recorded engine, when there is one; set before the sound starts.</summary>
        public EngineGrains recorded;
        Biquad recLp, bassLp, bassBp;
        float recG, recGT;
        const float RECORDED_LEVEL = 1.5f;

        public float Rpm => rpm;
        public int Gear => reverse ? -1 : gear + 1;
        public float Throttle => thrS;
        /// <summary>The indicator lamp, lit in step with the relay's tick.</summary>
        public bool IndicatorLit => indicator != 0 && indT >= 0f && indT < 0.35f;

        // The driveline: 0.35 m tyres, a 2.82 final drive and a nine-speed box, idle 720 rpm, limiter 6550.
        const float TYRE_R = 0.35f, FINAL = 2.82f, REV_RATIO = 4.8f, IDLE = 720f, LIMIT = 6550f, SHIFT = 0.16f;
        static readonly float[] RATIO = { 5.35f, 3.24f, 2.25f, 1.64f, 1.21f, 1.00f, 0.87f, 0.72f, 0.60f };
        // Firing order 1-5-4-2-6-3-7-8, a cylinder every 90 degrees of the crank; 1-4 are the right bank. Each
        // bank on its own fires 90, 180 and 270 degrees apart: that unevenness is the V8 burble.
        static readonly int[] BANK = { 0, 1, 0, 0, 1, 0, 1, 1 };
        static readonly float[] CYL = { 1.04f, 0.95f, 1.00f, 1.07f, 0.97f, 1.02f, 0.93f, 1.01f };

        const int BLOCK = 32;
        readonly float fs, dtBlock;
        uint seed = 0x2545F491u;
        int block;

        // Engine.
        float rpm = IDLE, rpmT = IDLE, kRpm, thrS, thrEff, toNext = 90f, boost, popEnergy, bov, flap, blipT, shiftT, holdT, prevThr;
        int gear, fireIdx, crackPending; bool reverse, limiterCut;
        readonly float[] pulse = new float[2], pop = new float[2];
        readonly float pulseDecay, popDecay, crackDecay, clickDecay, clickNoiseDecay, dropDecay;
        float crackEnv, idlePh, whistlePh, whinePh, wheelRpm;
        readonly Biquad[] pipeLo = new Biquad[2], pipeMid = new Biquad[2], pipeHi = new Biquad[2], body = new Biquad[2];
        Biquad muffler, intake, crackBp, bovBp, dcL, dcR;
        // The left bank's pipe is longer: its pulses arrive 1.7 ms late, which keeps the two banks' uneven
        // beats from merging back into an even hum.
        readonly float[] bankDelay = new float[256]; int bankW; readonly int bankLag;

        // Tyres, wind, rain.
        Biquad roadLp, treadBp, wetHp, squeal1, squeal2, windL, windR, rainBp;
        float roadA, treadA, wetA, squealA, windA, rainA, roadT, treadT, wetT, squealT, windT, rainT, kAmp;
        float squealF = 900f, squealWalk, gust, gustT, chatterPh;
        const int DROPS = 24;
        readonly float[] dropF = new float[DROPS], dropPh = new float[DROPS], dropA = new float[DROPS], dropPan = new float[DROPS];
        int nextDrop;

        // Indicator relay and horn.
        float indT = -1f, clickA, clickNoise, clickF1, clickF2, clickPh1, clickPh2, hornA, hornPh1, hornPh2;
        int lastInd;
        Biquad hornBp, hornLp;

        public CarSynth(float sampleRate)
        {
            fs = sampleRate;
            dtBlock = BLOCK / fs;
            pulseDecay = Decay(0.0011f); popDecay = Decay(0.0006f); crackDecay = Decay(0.012f);
            clickDecay = Decay(0.004f); clickNoiseDecay = Decay(0.0012f); dropDecay = Decay(0.0035f);
            kAmp = 1f - Decay(0.025f);
            kRpm = 1f - Decay(0.05f);
            bankLag = Math.Min(255, (int)(0.0017f * fs));
            for (int b = 0; b < 2; b++)
            {
                // The two banks' pipes a little different in length: dual exhaust, not one note doubled.
                float s = b == 0 ? 1f : 1.07f;
                pipeLo[b].BandPass(68f * s, 1.8f, fs);
                pipeMid[b].BandPass(185f * s, 2.6f, fs);
                pipeHi[b].BandPass(510f * s, 3.5f, fs);
                body[b].LowPass(600f, 0.7f, fs);
            }
            muffler.LowPass(1200f, 0.7f, fs);
            crackBp.BandPass(1700f, 0.9f, fs);
            bovBp.BandPass(2500f, 1.2f, fs);
            dcL.HighPass(22f, 0.7f, fs); dcR.HighPass(22f, 0.7f, fs);
            bassLp.LowPass(220f, 0.7f, fs); bassBp.BandPass(380f, 0.7f, fs);
            rainBp.BandPass(5200f, 0.5f, fs);
            wetHp.HighPass(2600f, 0.7f, fs);
            hornBp.BandPass(1900f, 0.9f, fs); hornLp.LowPass(3800f, 0.7f, fs);
        }

        float Decay(float tau) => MathF.Exp(-1f / (tau * fs));

        /// <summary>Fills an interleaved buffer: what OnAudioFilterRead hands over, or a file.</summary>
        public void Render(float[] data, int channels)
        {
            for (int i = 0; i < data.Length; i += channels)
            {
                if (--block < 0) { Control(); block = BLOCK - 1; }
                Sample(out float l, out float r);
                if (channels == 1) data[i] = 0.5f * (l + r);
                else
                {
                    data[i] = l; data[i + 1] = r;
                    for (int c = 2; c < channels; c++) data[i + c] = 0f;
                }
            }
        }

        // ---- Control rate: the driveline, the throttle and what the tyres are doing, every 32 samples.
        void Control()
        {
            float v = speed, a = accel, aV = MathF.Abs(v);
            // Acceleration in the direction of travel; backing up, a negative accel is the throttle.
            float drive = v < -0.05f ? -a : a;
            float power = MathF.Max(0.6f, 5f * (1f - aV / 42f));
            float want;
            if (drive > 0.05f) want = 0.15f + 0.85f * Clamp01(drive / power);
            else if (drive > -0.6f && aV > 0.5f) want = 0.06f + 0.3f * Sq(aV / 40f); // holding its speed
            else want = 0f;
            prevThr = thrS;
            thrS += (want - thrS) * (1f - MathF.Exp(-dtBlock / (want > thrS ? 0.06f : 0.1f)));

            wheelRpm = aV / TYRE_R * 60f / (2f * MathF.PI);
            reverse = v < -0.2f;
            float ratio;
            if (reverse) { gear = 0; ratio = REV_RATIO; }
            else
            {
                if (shiftT > 0f) shiftT -= dtBlock;
                if (holdT > 0f) holdT -= dtBlock;
                // A gear at a time, with a moment between: lifting off it doesn't run up four gears at once.
                if (shiftT <= 0f && holdT <= 0f)
                {
                    // Shifts up early cruising, late with the foot down; down again as the revs fall.
                    float r = wheelRpm * RATIO[gear] * FINAL;
                    float up = 2000f + 4300f * thrS * thrS, down = 1100f + 2000f * thrS * thrS;
                    if (gear < RATIO.Length - 1 && r > up)
                    {
                        gear++; shiftT = SHIFT; holdT = 0.45f;
                        if (thrS > 0.8f) crackPending = 2; // the AMG crack on a flat-out upshift
                    }
                    else if (gear > 0 && r < down) { gear--; shiftT = SHIFT * 0.8f; holdT = 0.3f; if (thrS < 0.3f && aV > 3f) blipT = 0.14f; }
                }
                ratio = RATIO[gear];
            }
            float geared = wheelRpm * ratio * FINAL;
            // The torque converter: pulling away the engine runs ahead of the wheels.
            float slipRpm = IDLE + 1500f * thrS;
            rpmT = SmoothMax(geared, slipRpm, 350f);
            // Idle hunts a little.
            idlePh += dtBlock * 0.9f;
            if (idlePh > 1f) idlePh -= 1f;
            rpmT += 12f * MathF.Sin(2f * MathF.PI * idlePh) * Clamp01(1f - geared / 900f);
            rpmT = MathF.Min(rpmT, LIMIT + 60f);
            limiterCut = rpm > LIMIT - 80f && thrS > 0.5f;
            kRpm = 1f - MathF.Exp(-1f / ((shiftT > 0f ? 0.08f : 0.045f) * fs));

            // Load: torque cut halfway through an upshift, a throttle blip matching the revs on a downshift.
            thrEff = thrS;
            if (shiftT > SHIFT * 0.4f) thrEff *= 0.3f;
            if (blipT > 0f) { blipT -= dtBlock; thrEff = MathF.Max(thrEff, 0.55f); }

            // Pops: build up under load at high revs, crackle out once the foot comes off.
            if (thrS > 0.5f && rpm > 2500f) popEnergy += (thrS - popEnergy) * (1f - MathF.Exp(-dtBlock / 0.5f));
            else popEnergy *= MathF.Exp(-dtBlock / 1.2f);

            // Turbos spool up slowly, and dump through the valve when the throttle shuts on boost.
            float boostWant = thrS * Clamp01((rpm - 1600f) / 1800f);
            boost += (boostWant - boost) * (1f - MathF.Exp(-dtBlock / (boostWant > boost ? 0.6f : 0.3f)));
            if (thrS < 0.25f && prevThr >= 0.25f && boost > 0.4f) { bov = boost; boost *= 0.3f; }
            bov *= MathF.Exp(-dtBlock / 0.35f);
            bovBp.BandPass(1400f + 2600f * bov, 1.4f, fs);

            // The exhaust flaps open with load and revs: brighter and louder.
            float flapWant = Clamp01((thrEff - 0.45f) * 3f + (rpm - 3800f) / 1500f);
            flap += (flapWant - flap) * (1f - MathF.Exp(-dtBlock / 0.2f));
            for (int b = 0; b < 2; b++) body[b].LowPass(300f + 1300f * thrEff + rpm * 0.12f, 0.8f, fs);
            muffler.LowPass(1300f + 3400f * flap, 0.7f, fs);
            intake.BandPass(900f + rpm * 0.25f, 1.4f, fs);
            if (recorded != null)
            {
                // The recording is all under load (or idling): off the throttle it is played quieter and duller.
                float on = Clamp01(thrEff / 0.6f);
                bool idle = recorded.Idling;
                // Every grain comes at one loudness: idle quieter, and louder with the throttle and the revs.
                recGT = RECORDED_LEVEL * (idle ? 0.4f : (0.3f + 0.7f * on) * (0.75f + 0.25f * Clamp01(rpm / 5000f)));
                // Idling there's no engine above 2.5 kHz in the recording, only its hiss.
                recLp.LowPass(idle ? 2500f : 700f + 9000f * on * on, 0.7f, fs);
            }

            // Tyres: rolling roar, hiss in the wet, squeal past the grip in a turn or under hard braking.
            float sp = MathF.Min(aV, 45f) / 30f;
            roadT = 0.30f * MathF.Pow(sp, 1.3f);
            treadT = 0.06f * sp * sp;
            roadLp.LowPass(140f + 550f * sp, 0.7f, fs); // a rumble, not a hiss
            treadBp.BandPass(620f + 260f * sp, 1.2f, fs);
            float r01 = Clamp01(rain);
            wetT = aV > 0.5f ? r01 * (0.02f + 0.30f * MathF.Pow(Clamp01(aV / 25f), 1.2f)) : 0f;
            float lat = aV * aV / 2.9f * MathF.Tan(MathF.Min(MathF.Abs(steer), 0.6f));
            float slip = Clamp01((lat - 5.5f) / 3.5f);
            if (drive < -7.5f && aV > 2f) slip += Clamp01((-drive - 7.5f) / 1.5f);
            if (drive > 4.3f && aV < 2.5f && !reverse) slip += 0.35f * (1f - aV / 2.5f); // a chirp pulling away flat out
            slip = MathF.Min(1f, slip) * (1f - 0.65f * r01);
            squealT = 0.5f * MathF.Pow(slip, 1.3f);
            squealWalk += (Rand() - 0.5f) * 40f;
            squealWalk *= 0.97f;
            squealF = 820f + 280f * slip + squealWalk;
            squeal1.BandPass(squealF, 22f, fs);
            squeal2.BandPass(squealF * 1.63f, 18f, fs);

            // Wind, gusting.
            gustT += dtBlock;
            if (gustT > 0.7f) { gustT = 0f; gust = 0.7f + 0.6f * Rand(); }
            windT = 0.35f * Sq(MathF.Min(aV, 45f) / 40f) * (gust == 0f ? 1f : gust);
            windL.BandPass(240f + 22f * aV, 0.6f, fs);
            windR.BandPass(260f + 22f * aV, 0.6f, fs);
            rainT = 0.05f * r01;

            // Indicator relay: about 85 ticks a minute, a tick on, a softer tock off.
            int ind = indicator;
            if (ind == 0) indT = -1f;
            else
            {
                if (lastInd == 0 || indT < 0f) { indT = 0f; Click(true); }
                else
                {
                    float before = indT;
                    indT += dtBlock;
                    if (before < 0.35f && indT >= 0.35f) Click(false);
                    if (indT >= 0.7f) { indT -= 0.7f; Click(true); }
                }
            }
            lastInd = ind;
        }

        void Click(bool on)
        {
            clickA = on ? 0.09f : 0.06f; clickNoise = on ? 0.05f : 0.03f;
            clickF1 = on ? 2350f : 1550f; clickF2 = on ? 3900f : 2700f;
            clickPh1 = clickPh2 = 0f;
        }

        // ---- Sample rate.
        void Sample(out float outL, out float outR)
        {
            // The crank turns rpm/60 turns a second; a cylinder fires every 90 degrees.
            float degPerSample = rpm * 6f / fs;
            toNext -= degPerSample;
            // A cylinder every 90 degrees, each a touch early or late: no two cycles burn quite alike.
            while (toNext <= 0f) { Fire(-toNext / degPerSample); toNext += 90f + Noise() * (2f + 3f * (1f - thrEff)); }
            rpm += (rpmT - rpm) * kRpm;

            float n1 = Noise(), n2 = Noise(), n3 = Noise(), n4 = Noise();
            float e0 = pulse[0] * (0.7f + 0.7f * n1) + pop[0] * (0.5f + 0.9f * n1);
            float e1 = pulse[1] * (0.7f + 0.7f * n2) + pop[1] * (0.5f + 0.9f * n2);
            pulse[0] *= pulseDecay; pulse[1] *= pulseDecay; pop[0] *= popDecay; pop[1] *= popDecay;
            bankDelay[bankW] = Pipe(1, e1) * 0.85f;
            float ex = Pipe(0, e0) + bankDelay[(bankW - bankLag + 256) & 255];
            bankW = (bankW + 1) & 255;
            float drive = 1.4f + 2.4f * thrEff;
            float engine = muffler.Run(MathF.Tanh(ex * drive)) * (0.7f + 0.3f * rpm / 6500f);
            var rec = recorded;
            if (rec != null)
            {
                recG += (recGT - recG) * kAmp;
                float rv = recLp.Run(rec.Next(rpm, thrEff));
                // An idling V8 is all 56 and 112 Hz, which a laptop's speakers can't play: left alone only the
                // recording's hiss came through. The low notes' overtones, made by bending them, carry the
                // rumble up where small speakers reach (the ear hears the missing low note from them).
                float low = bassLp.Run(rv);
                float bent = MathF.Tanh(low * 30f + 0.4f) - 0.38f;
                rv += bassBp.Run(bent) * 0.2f;
                engine += rv * recG;
            }
            // Combustion roar through the intake, the cracks, the turbos and the dump valve.
            float firing = pulse[0] + pulse[1];
            engine += intake.Run(n3) * firing * thrEff * (rpm / 6500f) * 0.5f;
            engine += crackBp.Run(n4) * crackEnv * 0.9f;
            crackEnv *= crackDecay;
            whistlePh += (2500f + 8500f * boost) / fs; if (whistlePh > 1f) whistlePh -= 1f;
            engine += MathF.Sin(2f * MathF.PI * whistlePh) * 0.012f * boost * boost;
            engine += bovBp.Run(n2) * bov * 0.35f;
            if (reverse)
            {
                // Straight-cut reverse gear whine.
                whinePh += wheelRpm * REV_RATIO * 9f / 60f / fs; if (whinePh > 1f) whinePh -= 1f;
                engine += MathF.Sin(2f * MathF.PI * whinePh) * 0.025f * Clamp01(wheelRpm / 100f);
            }

            roadA += (roadT - roadA) * kAmp; treadA += (treadT - treadA) * kAmp; wetA += (wetT - wetA) * kAmp;
            squealA += (squealT - squealA) * kAmp; windA += (windT - windA) * kAmp; rainA += (rainT - rainA) * kAmp;
            float tyres = roadLp.Run(n3) * roadA + treadBp.Run(n1) * treadA + wetHp.Run(n4) * wetA;
            if (squealA > 1e-4f)
            {
                chatterPh += 23f / fs; if (chatterPh > 1f) chatterPh -= 1f;
                float chatter = 0.75f + 0.25f * MathF.Sin(2f * MathF.PI * chatterPh);
                tyres += (squeal1.Run(n2) * 4f + squeal2.Run(n1) * 2f) * squealA * chatter;
            }
            float m = engine + tyres;
            float l = m, r = m;
            float wl = windL.Run(Noise()) * windA, wr = windR.Run(Noise()) * windA;
            l += wl; r += wr;

            // Rain on the roof: a hiss and a scatter of drops, each somewhere left or right.
            if (rainA > 1e-4f)
            {
                float hiss = rainBp.Run(Noise()) * rainA;
                l += hiss; r += hiss;
                if (Rand() < 420f * rainA / 0.05f / fs)
                {
                    int d = nextDrop; nextDrop = (nextDrop + 1) % DROPS;
                    dropF[d] = 1500f + 4500f * Rand(); dropPh[d] = 0f; dropA[d] = (0.01f + 0.05f * Rand() * Rand()) * rainA / 0.05f; dropPan[d] = Rand();
                }
                for (int d = 0; d < DROPS; d++)
                {
                    if (dropA[d] < 1e-4f) continue;
                    dropPh[d] += dropF[d] / fs; if (dropPh[d] > 1f) dropPh[d] -= 1f;
                    float s = MathF.Sin(2f * MathF.PI * dropPh[d]) * dropA[d];
                    dropA[d] *= dropDecay;
                    l += s * (1f - dropPan[d]); r += s * dropPan[d];
                }
            }

            // Indicator.
            if (clickA > 1e-4f)
            {
                clickPh1 += clickF1 / fs; if (clickPh1 > 1f) clickPh1 -= 1f;
                clickPh2 += clickF2 / fs; if (clickPh2 > 1f) clickPh2 -= 1f;
                float c = (MathF.Sin(2f * MathF.PI * clickPh1) + 0.6f * MathF.Sin(2f * MathF.PI * clickPh2)) * clickA + n3 * clickNoise;
                clickA *= clickDecay; clickNoise *= clickNoiseDecay;
                l += c; r += c;
            }

            // Horn: two notes a third apart, buzzy, through the horn's trumpet.
            float hw = horn ? 1f : 0f;
            hornA += (hw - hornA) * (horn ? 0.004f : 0.0016f) * 48000f / fs;
            if (hornA > 1e-4f)
            {
                hornPh1 += 415f / fs; if (hornPh1 > 1f) hornPh1 -= 1f;
                hornPh2 += 494f / fs; if (hornPh2 > 1f) hornPh2 -= 1f;
                float saw = Saw(hornPh1, 415f / fs) + Saw(hornPh2, 494f / fs);
                float hs = (hornBp.Run(saw) * 1.6f + hornLp.Run(saw) * 0.35f) * hornA * 0.35f;
                l += hs; r += hs;
            }

            float vol = volume;
            outL = MathF.Tanh(dcL.Run(l) * vol);
            outR = MathF.Tanh(dcR.Run(r) * vol);
        }

        float Pipe(int b, float e) =>
            pipeLo[b].Run(e) * 1.1f + pipeMid[b].Run(e) * 0.8f + pipeHi[b].Run(e) * 0.35f + body[b].Run(e) * 0.9f;

        void Fire(float late)
        {
            int c = fireIdx; fireIdx = (fireIdx + 1) & 7;
            int b = BANK[c];
            // With a recording the engine's own note is that; the pulses here only carry the pops.
            float a = recorded != null ? 0f : (0.45f + 0.55f * thrEff) * CYL[c] * (1f + (0.1f + 0.15f * (1f - thrEff)) * Noise());
            if (limiterCut && (c & 1) == 0) a *= 0.03f; // the limiter cutting cylinders
            pulse[b] += a * MathF.Pow(pulseDecay, late);
            bool crack = crackPending > 0;
            if (crack || (thrEff < 0.1f && rpm > 1700f && popEnergy > 0.05f && Rand() < 0.12f * popEnergy))
            {
                float p = (0.6f + 0.8f * Rand()) * (crack ? 0.9f : popEnergy);
                if (crack) crackPending--;
                pop[b] += 1.5f * p;
                crackEnv = MathF.Max(crackEnv, p);
            }
        }

        // A sawtooth without the aliasing hiss (poly-BLEP).
        static float Saw(float ph, float dph)
        {
            float s = 2f * ph - 1f;
            if (ph < dph) { float t = ph / dph; s -= t + t - t * t - 1f; }
            else if (ph > 1f - dph) { float t = (ph - 1f) / dph; s -= t * t + t + t + 1f; }
            return s;
        }

        float Noise()
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            return (seed & 0xFFFFFF) / (float)0x800000 - 1f;
        }
        float Rand() => 0.5f + 0.5f * Noise();
        static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
        static float Sq(float x) => x * x;
        static float SmoothMax(float a, float b, float k) => 0.5f * (a + b + MathF.Sqrt((a - b) * (a - b) + k * k));

        /// <summary>A two-pole filter (RBJ cookbook, transposed direct form II): safe to retune every block.</summary>
        struct Biquad
        {
            float b0, b1, b2, a1, a2, z1, z2;

            public void BandPass(float f, float q, float fs)
            {
                Prep(f, q, fs, out float c, out float al, out float a0);
                b0 = al / a0; b1 = 0f; b2 = -al / a0; a1 = -2f * c / a0; a2 = (1f - al) / a0;
            }
            public void LowPass(float f, float q, float fs)
            {
                Prep(f, q, fs, out float c, out float al, out float a0);
                b0 = (1f - c) / 2f / a0; b1 = (1f - c) / a0; b2 = b0; a1 = -2f * c / a0; a2 = (1f - al) / a0;
            }
            public void HighPass(float f, float q, float fs)
            {
                Prep(f, q, fs, out float c, out float al, out float a0);
                b0 = (1f + c) / 2f / a0; b1 = -(1f + c) / a0; b2 = b0; a1 = -2f * c / a0; a2 = (1f - al) / a0;
            }
            static void Prep(float f, float q, float fs, out float c, out float al, out float a0)
            {
                float w = 2f * MathF.PI * MathF.Min(f, fs * 0.45f) / fs;
                c = MathF.Cos(w); al = MathF.Sin(w) / (2f * q); a0 = 1f + al;
            }
            public float Run(float x)
            {
                // A whisper of DC keeps a filter left ringing down to silence from reaching the denormal
                // floats, which the processor handles a hundred times slower (it cost 70% of a core).
                x += 1e-20f;
                float y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }
        }
    }
}
