// Runs the trained driving model inside the simulator: five times a second it takes the picture the
// windscreen camera sees (the same camera, size and pose the training data was recorded with), runs the
// model on it, and hands its steering and acceleration to the simulation. In "shadow" mode the autopilot
// still drives and the two are only compared; in "AI drives" mode the model has the wheel and the autopilot
// is its safety driver (see Simulation.ModelOrExpert).
using System.Threading.Tasks;
using UnityEngine;

namespace OctoDrive
{
    public class ModelDriver
    {
        public enum Mode { Off, Shadow, Drives }
        public const int W = 320, H = 160;
        public const float EVERY = 0.2f, FOV = 60f;

        public DriverNet net;
        public DriverNet.Output last;
        /// <summary>Milliseconds the model took for its last answer.</summary>
        public float lastMs;
        RenderTexture rt; Texture2D tex;
        /// <summary>The last picture taken.</summary>
        public Texture2D Picture => tex;
        float nextAt = -1f;
        Task<(DriverNet.Output o, float ms)> pending;

        /// <summary>The model from Resources/driver_unity.bytes (written by train/train_unity.py), or null if there is none yet.</summary>
        public static ModelDriver Load()
        {
            var asset = Resources.Load<TextAsset>("driver_unity");
            return asset == null ? null : new ModelDriver { net = DriverNet.Load(asset.bytes) };
        }

        /// <summary>Where a car's forward camera is: over the bonnet's front half, looking ahead and a little down.
        /// (From the windscreen's top the bonnet filled 45% of the picture.)</summary>
        public static void PlaceCamera(Simulation s, Camera cam)
        {
            var e = s.ego;
            var yaw = World.Yaw(e.heading);
            cam.transform.SetPositionAndRotation(World.ToUnity(e.x, 0f, e.z) + Vector3.up * 1.3f + yaw * Vector3.forward * 1.5f, yaw * Quaternion.Euler(2f, 0f, 0f));
        }

        public const int LEFT = 0, STRAIGHT = 1, RIGHT = 2, LANE_LEFT = 3, LANE_RIGHT = 4, COMMANDS = 5;
        /// <summary>What the route asks of the driver now: turn left or right at the junction coming up (from 45 m
        /// before it), move a lane to the left or right (while the route's lane change is under way: the same
        /// picture with the wheel turned and no word why taught a model nothing), else straight on. The
        /// recordings carry this number, so the model is asked in Play exactly as it was taught.</summary>
        public static int Command(Simulation s)
        {
            if (s.plan.at >= 0 && s.plan.turn != 0)
            {
                float toTurn = (World.RoadPos(s.plan.at) - s.route.Along(s.ego.x, s.ego.z)) * s.route.dir;
                if (s.plan.active || (toTurn > 0f && toTurn < 45f)) return s.plan.turn < 0 ? LEFT : RIGHT;
            }
            if (s.route.Changing) return s.route.lane == 0 ? LANE_LEFT : LANE_RIGHT;
            return STRAIGHT;
        }

        /// <summary>The picture from the car's camera, W x H, rendered with the main camera (so with its colour
        /// grading, as the training pictures were) and put back as it was.</summary>
        public Texture2D Look(Simulation s, Camera cam)
        {
            if (rt == null) { rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 }; tex = new Texture2D(W, H, TextureFormat.RGB24, false); }
            var t = cam.transform;
            Vector3 p = t.position; Quaternion r = t.rotation; float fov = cam.fieldOfView; var target = cam.targetTexture;
            PlaceCamera(s, cam);
            cam.fieldOfView = FOV; cam.aspect = (float)W / H;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = target;
            var active = RenderTexture.active;
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = active;
            cam.fieldOfView = fov; cam.ResetAspect(); t.SetPositionAndRotation(p, r);
            return tex;
        }

        /// <summary>The picture as the model takes it: halved (each 2 x 2 averaged), red, green and blue planes, top row first.</summary>
        public float[] Planes(Texture2D picture)
        {
            var px = picture.GetPixels32(); // bottom row first
            int w = net.W, h = net.H, plane = w * h;
            var x = new float[3 * plane];
            for (int y = 0; y < h; y++)
            {
                int r0 = (H - 1 - 2 * y) * W, r1 = r0 - W;
                for (int c = 0; c < w; c++)
                {
                    var a = px[r0 + 2 * c]; var b = px[r0 + 2 * c + 1]; var d = px[r1 + 2 * c]; var e = px[r1 + 2 * c + 1];
                    int at = y * w + c;
                    x[at] = (a.r + b.r + d.r + e.r) / 1020f;
                    x[plane + at] = (a.g + b.g + d.g + e.g) / 1020f;
                    x[2 * plane + at] = (a.b + b.b + d.b + e.b) / 1020f;
                }
            }
            return x;
        }

        void Give(Simulation s, DriverNet.Output o, float ms)
        {
            last = o; lastMs = ms;
            s.modelCommand = new Command { steer = o.steer, accel = o.accel };
            s.modelStamp = s.time;
        }

        /// <summary>One look and one answer, there and then (the tests and the recorder; a frame waits for it).</summary>
        public void RunNow(Simulation s, Camera cam)
        {
            var x = Planes(Look(s, cam));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var o = net.Run(x, s.ego.v, Command(s));
            Give(s, o, (float)watch.Elapsed.TotalMilliseconds);
        }

        /// <summary>Called every frame while playing: a look every EVERY seconds, the model run on another thread
        /// so the picture on screen does not stutter for it, its answer taken when it is ready.</summary>
        public void Tick(Simulation s, Camera cam)
        {
            if (pending != null && pending.IsCompleted)
            {
                if (pending.Status == TaskStatus.RanToCompletion) Give(s, pending.Result.o, pending.Result.ms);
                pending = null;
            }
            // (Another simulation, its clock behind the last one's, as each exam station is: look at once. It
            // waited for the old clock's time, minutes, and the safety driver drove the station.)
            if (s.time < nextAt - 2f * EVERY) nextAt = -1f;
            if (pending != null || s.time < nextAt) return;
            nextAt = s.time + EVERY;
            var x = Planes(Look(s, cam));
            float v = s.ego.v; int command = Command(s);
            pending = Task.Run(() =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var o = net.Run(x, v, command);
                return (o, (float)watch.Elapsed.TotalMilliseconds);
            });
        }

        public void Release()
        {
            if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); rt = null; tex = null; }
        }
    }
}
