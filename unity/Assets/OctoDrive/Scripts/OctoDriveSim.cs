// Runs the simulation and keeps the 3D scene in step with it: the city, the traffic, the
// self-driving car, the chase camera and the car's display.
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    [ExecuteAlways]
    public class OctoDriveSim : MonoBehaviour
    {
        public enum CameraMode { Chase, Low, Orbit, Top }

        [Header("Camera")]
        public Camera mainCamera;
        public CameraMode cameraMode = CameraMode.Chase;
        [Header("Time")]
        [Range(0f, 4f)] public float timeScale = 1f;
        [Tooltip("0 = day, 1 = night")] [Range(0f, 1f)] public float night = 0f;
        public UnityEngine.Light sun;

        public Simulation sim;
        public CityBuilder city;
        public CarDisplay display;
        GameObject world, egoCar;
        readonly List<GameObject> npcCars = new List<GameObject>();
        readonly List<List<Renderer>> npcBrakes = new List<List<Renderer>>();
        List<Renderer> egoBrakes;
        float accumulator;
        public float orbit;
        Vector3 camVel;
        float appliedNight = -1f;

        const float DT = 1f / 60f;

        void OnEnable()
        {
            if (Application.isPlaying) Init();
        }

        void OnDisable()
        {
            if (!Application.isPlaying) Clear();
        }

        /// <summary>Builds everything. Safe to call again; the editor tools use it outside play mode.</summary>
        public void Init()
        {
            Clear();
            sim = new Simulation();
            world = new GameObject("OctoDrive World") { hideFlags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave };
            world.transform.SetParent(transform, false);
            city = new CityBuilder();
            city.Build(world.transform);

            egoCar = Look.Car("Ego", new Color(0.92f, 0.93f, 0.95f), false, out egoBrakes);
            egoCar.transform.SetParent(world.transform, false);
            foreach (var n in sim.traffic.npcs)
            {
                var car = Look.Car("Car", Look.Paints[n.paint], false, out var brakes);
                car.transform.SetParent(world.transform, false);
                npcCars.Add(car);
                npcBrakes.Add(brakes);
            }

            display = new CarDisplay();
            display.Build(world.transform, sim);
            if (mainCamera == null) mainCamera = Camera.main;
            Sync(true);
        }

        void Clear()
        {
            if (world != null) DestroyImmediate(world);
            npcCars.Clear(); npcBrakes.Clear();
            if (display != null) display.Release();
            display = null; sim = null;
        }

        void Update()
        {
            if (!Application.isPlaying || sim == null) return;
            if (Input.GetKeyDown(KeyCode.C)) cameraMode = (CameraMode)(((int)cameraMode + 1) % 4);
            if (Input.GetKeyDown(KeyCode.N)) night = night > 0.5f ? 0f : 1f;
            if (Input.GetKeyDown(KeyCode.R)) sim.Respawn();
            accumulator += Time.deltaTime * timeScale;
            int steps = 0;
            while (accumulator >= DT && steps < 12) { sim.Step(DT); accumulator -= DT; steps++; }
            if (steps == 12) accumulator = 0f;
            Sync(false, Time.deltaTime);
        }

        /// <summary>Runs the simulation for `seconds` without drawing; used by the editor capture tool.</summary>
        public void Advance(float seconds)
        {
            for (float t = 0; t < seconds; t += DT) sim.Step(DT);
            Sync(true);
        }

        public void Sync(bool snapCamera, float dt = 0f)
        {
            var e = sim.ego;
            egoCar.transform.SetPositionAndRotation(World.ToUnity(e.x, 0f, e.z), World.Yaw(e.heading));
            SetBrakes(egoBrakes, e.accel < -0.4f || e.v < 0.3f);
            for (int n = 0; n < npcCars.Count; n++)
            {
                var c = sim.traffic.npcs[n];
                npcCars[n].transform.SetPositionAndRotation(World.ToUnity(c.x, 0f, c.z), World.Yaw(c.heading));
                SetBrakes(npcBrakes[n], c.braking);
            }
            city.UpdateSignals(sim.time);
            display.Sync(sim);
            ApplyNight();
            PlaceCamera(snapCamera, dt);
        }

        static void SetBrakes(List<Renderer> lights, bool on)
        {
            var mat = Look.Get(on ? "BrakeOn" : "Taillight");
            foreach (var r in lights) if (r.sharedMaterial != mat) r.sharedMaterial = mat;
        }

        void ApplyNight()
        {
            if (Mathf.Approximately(appliedNight, night)) return;
            appliedNight = night;
            foreach (var f in city.facades) f.SetColor("_EmissionColor", Color.white * Mathf.Lerp(0.002f, 0.9f, night));
            Look.Get("LampOn").SetColor("_EmissionColor", new Color(1f, 0.85f, 0.6f) * Mathf.Lerp(0.5f, 8f, night));
            Look.Get("Headlight").SetColor("_EmissionColor", new Color(1f, 0.97f, 0.9f) * Mathf.Lerp(1.5f, 12f, night));
            if (sun != null)
            {
                sun.intensity = Mathf.Lerp(1.5f, 0.05f, night);
                sun.color = Color.Lerp(new Color(1f, 0.93f, 0.82f), new Color(0.55f, 0.65f, 1f), night);
            }
            RenderSettings.ambientIntensity = Mathf.Lerp(1f, 0.35f, night);
            if (RenderSettings.skybox != null) RenderSettings.skybox.SetFloat("_Exposure", Mathf.Lerp(1.15f, 0.04f, night));
            RenderSettings.fogColor = Color.Lerp(new Color(0.70f, 0.76f, 0.84f), new Color(0.03f, 0.04f, 0.07f), night);
        }

        void PlaceCamera(bool snap, float dt)
        {
            if (mainCamera == null) return;
            var e = sim.ego;
            Vector3 car = World.ToUnity(e.x, 0f, e.z);
            Quaternion yaw = World.Yaw(e.heading);
            Vector3 fwd = yaw * Vector3.forward;
            Vector3 pos, look;
            switch (cameraMode)
            {
                case CameraMode.Low:
                    pos = car - fwd * 5.5f + Vector3.up * 1.1f + yaw * Vector3.right * 1.6f;
                    look = car + fwd * 6f + Vector3.up * 0.9f;
                    break;
                case CameraMode.Orbit:
                    orbit += dt * 12f;
                    pos = car + Quaternion.Euler(0, orbit, 0) * new Vector3(0, 2.4f, -8.5f);
                    look = car + Vector3.up * 0.9f;
                    break;
                case CameraMode.Top:
                    pos = car - fwd * 18f + Vector3.up * 26f;
                    look = car + fwd * 12f;
                    break;
                default:
                    pos = car - fwd * 7.5f + Vector3.up * 2.7f;
                    look = car + fwd * 10f + Vector3.up * 1.0f;
                    break;
            }
            var t = mainCamera.transform;
            if (snap || dt <= 0f) t.position = pos;
            else t.position = Vector3.SmoothDamp(t.position, pos, ref camVel, 0.25f);
            t.rotation = Quaternion.LookRotation(look - t.position, Vector3.up);
        }

        void OnGUI()
        {
            if (sim == null || display == null) return;
            display.DrawGui();
            var e = sim.ego;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(16, 12, 600, 24), $"OctoDrive  ·  {e.v * 3.6f:0} km/h  ·  red lights run: {sim.redRuns}  ·  C camera  N night  R new start", style);
        }
    }
}
