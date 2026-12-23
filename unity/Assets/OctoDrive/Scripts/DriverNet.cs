// The trained driving model, run on the processor in plain C# (no package needed): four convolutions and
// three dense layers, read from the `driver_unity.bytes` file that train/train_unity.py writes. From the
// windscreen camera's picture, the speed and the route's next turn it gives a steering angle and an
// acceleration, and (its helpers) the colour of the light ahead and the distance to the nearest thing in front.
using System;
using System.IO;

namespace OctoDrive
{
    public class DriverNet
    {
        public struct Output { public float steer, accel, dist; public int light; public float lightSure; }
        public static readonly string[] Lights = { "None", "Red", "Yellow", "Green" };

        public int W, H;
        float steerScale, accelScale, speedScale, distScale;
        float[][] weight, bias; int[][] shape;

        public static DriverNet Load(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            if (new string(r.ReadChars(4)) != "ODRV") throw new InvalidDataException("not a driver model");
            int version = r.ReadInt32();
            if (version != 1) throw new InvalidDataException("driver model version " + version);
            var n = new DriverNet { W = r.ReadInt32(), H = r.ReadInt32(), steerScale = r.ReadSingle(), accelScale = r.ReadSingle(), speedScale = r.ReadSingle(), distScale = r.ReadSingle() };
            int layers = r.ReadInt32();
            n.weight = new float[layers][]; n.bias = new float[layers][]; n.shape = new int[layers][];
            for (int l = 0; l < layers; l++)
            {
                int dims = r.ReadInt32(), count = 1;
                n.shape[l] = new int[dims];
                for (int d = 0; d < dims; d++) { n.shape[l][d] = r.ReadInt32(); count *= n.shape[l][d]; }
                n.weight[l] = Floats(r, count);
                n.bias[l] = Floats(r, n.shape[l][0]);
            }
            return n;
        }

        static float[] Floats(BinaryReader r, int count)
        {
            var f = new float[count];
            Buffer.BlockCopy(r.ReadBytes(count * 4), 0, f, 0, count * 4);
            return f;
        }

        /// <summary>One layer of convolution (weights [out, in, k, k]) with a ReLU after it.</summary>
        static float[] Conv(float[] x, int cin, int h, int w, float[] wt, float[] b, int cout, int k, int stride, int pad, out int ho, out int wo)
        {
            ho = (h + 2 * pad - k) / stride + 1; wo = (w + 2 * pad - k) / stride + 1;
            var y = new float[cout * ho * wo];
            int kk = k * k;
            for (int co = 0; co < cout; co++)
            {
                int wBase = co * cin * kk;
                for (int oy = 0; oy < ho; oy++)
                {
                    int iy0 = oy * stride - pad;
                    for (int ox = 0; ox < wo; ox++)
                    {
                        int ix0 = ox * stride - pad;
                        float sum = b[co];
                        for (int ci = 0; ci < cin; ci++)
                        {
                            int xBase = ci * h * w, wci = wBase + ci * kk;
                            for (int ky = 0; ky < k; ky++)
                            {
                                int iy = iy0 + ky;
                                if (iy < 0 || iy >= h) continue;
                                int row = xBase + iy * w, wrow = wci + ky * k;
                                for (int kx = 0; kx < k; kx++)
                                {
                                    int ix = ix0 + kx;
                                    if (ix < 0 || ix >= w) continue;
                                    sum += x[row + ix] * wt[wrow + kx];
                                }
                            }
                        }
                        y[(co * ho + oy) * wo + ox] = sum > 0f ? sum : 0f;
                    }
                }
            }
            return y;
        }

        static float[] Dense(float[] x, float[] wt, float[] b, int nout, bool relu)
        {
            int nin = x.Length;
            var y = new float[nout];
            for (int o = 0; o < nout; o++)
            {
                float sum = b[o]; int at = o * nin;
                for (int i = 0; i < nin; i++) sum += x[i] * wt[at + i];
                y[o] = relu && sum < 0f ? 0f : sum;
            }
            return y;
        }

        /// <summary>The raw outputs (steer and acceleration still scaled, 4 light scores, distance) for a picture
        /// given as red, green and blue planes (each H rows of W, top row first, 0..1) and the 4 extra inputs.</summary>
        public float[] Raw(float[] image, float[] extra)
        {
            var x = Conv(image, 3, H, W, weight[0], bias[0], shape[0][0], shape[0][2], 2, 2, out int h, out int w);
            for (int l = 1; l < 4; l++) x = Conv(x, shape[l][1], h, w, weight[l], bias[l], shape[l][0], shape[l][2], 2, 1, out h, out w);
            var flat = new float[x.Length + extra.Length];
            Array.Copy(x, flat, x.Length); Array.Copy(extra, 0, flat, x.Length, extra.Length);
            var y = Dense(flat, weight[4], bias[4], shape[4][0], true);
            y = Dense(y, weight[5], bias[5], shape[5][0], true);
            return Dense(y, weight[6], bias[6], shape[6][0], false);
        }

        /// <summary>How many extra inputs the model takes after the picture: the speed, then one for each command it knows.</summary>
        public int Extras => shape[4][1] - shape[3][0] * (H / 16) * (W / 16);

        /// <summary>`command`: what the route asks for now, as ModelDriver.Command gives it (0 turn left at the
        /// junction coming up, 1 straight on, 2 turn right, 3 move a lane to the left, 4 to the right). A model
        /// trained with fewer commands takes the ones it does not know as "straight on".</summary>
        public Output Run(float[] image, float speed, int command)
        {
            var extra = new float[Extras];
            extra[0] = speed / speedScale; extra[1 + (command < extra.Length - 1 ? command : 1)] = 1f;
            var o = Raw(image, extra);
            int best = 0; float max = float.NegativeInfinity, norm = 0f;
            for (int i = 0; i < 4; i++) if (o[2 + i] > max) { max = o[2 + i]; best = i; }
            for (int i = 0; i < 4; i++) norm += (float)Math.Exp(o[2 + i] - max);
            return new Output { steer = o[0] * steerScale, accel = o[1] * accelScale, light = best, lightSure = 1f / norm, dist = Math.Max(0f, o[6]) * distScale };
        }

        /// <summary>Runs the known pictures train_unity.py saved with the model and returns the largest difference
        /// from its answers (should be about 1e-5).</summary>
        public float Check(byte[] check)
        {
            int n = 2, px = 3 * W * H;
            var f = new float[check.Length / 4];
            Buffer.BlockCopy(check, 0, f, 0, f.Length * 4);
            float worst = 0f;
            for (int i = 0; i < n; i++)
            {
                var image = new float[px]; Array.Copy(f, i * px, image, 0, px);
                int ex = Extras;
                var extra = new float[ex]; Array.Copy(f, n * px + i * ex, extra, 0, ex);
                var o = Raw(image, extra);
                for (int k = 0; k < 7; k++) worst = Math.Max(worst, Math.Abs(o[k] - f[n * px + n * ex + i * 7 + k]));
            }
            return worst;
        }
    }
}
