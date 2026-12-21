// What stands in the road on a random day, drawn: roadworks closing a lane (a red and white barrier, a taper of
// cones across the lane, cones along the open side, a dug-up patch) and vans double-parked in the kerb lane with
// their hazard lights blinking. Where they are and how the traffic gets round them is in SimCore (Traffic.blockers).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OctoDrive
{
    public class Hazards
    {
        readonly List<Renderer> flashers = new List<Renderer>();
        readonly GameObject root;
        static Material cone, band, white, red, dirt, van, glass, tyre, flashOn, flashOff;

        static void Mats()
        {
            if (cone != null) return;
            cone = Look.Solid("Cone", new Color(1f, 0.33f, 0.05f), 0.45f);
            band = Look.Solid("Cone band", new Color(0.92f, 0.92f, 0.9f), 0.7f);
            white = Look.Solid("Barrier white", new Color(0.9f, 0.9f, 0.88f), 0.5f);
            red = Look.Solid("Barrier red", new Color(0.75f, 0.06f, 0.05f), 0.5f);
            dirt = Look.Solid("Dug earth", new Color(0.24f, 0.18f, 0.13f), 0.1f);
            van = Look.Solid("Van paint", new Color(0.88f, 0.89f, 0.9f), 0.55f, 0.1f);
            glass = Look.Solid("Van glass", new Color(0.05f, 0.06f, 0.07f), 0.9f);
            tyre = Look.Solid("Van tyre", new Color(0.04f, 0.04f, 0.04f), 0.2f);
            flashOn = Look.Get("LampYellow"); flashOff = Look.Get("LampOff");
        }

        public Hazards(Transform parent, List<Npc> blockers)
        {
            Mats();
            root = new GameObject("Road hazards");
            root.transform.SetParent(parent, false);
            foreach (var b in blockers)
            {
                var go = new GameObject(b.kind == Npc.WORKS ? "Roadworks" : "Double-parked van");
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(World.ToUnity(b.x, 0f, b.z), World.Yaw(b.heading));
                if (b.kind == Npc.WORKS) Works(go, b); else Van(go);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        static GameObject Part(GameObject parent, Mesh mesh, Material m, float x, float y, float z, float sx, float sy, float sz)
            => Look.Part(parent, mesh, m, new Vector3(x, y, z), new Vector3(sx, sy, sz));

        /// <summary>A traffic cone, 0.75 m: orange, two white bands, a black square foot.</summary>
        static void Cone(GameObject parent, float x, float z)
        {
            Part(parent, Look.Cube, tyre, x, 0.02f, z, 0.38f, 0.04f, 0.38f);
            float[] r = { 0.15f, 0.125f, 0.10f, 0.075f, 0.05f, 0.03f };
            for (int i = 0; i < r.Length; i++)
                Part(parent, Look.Cylinder, i == 2 || i == 4 ? band : cone, x, 0.04f + 0.12f * i + 0.06f, z, r[i] * 2f, 0.06f, r[i] * 2f);
        }

        // Local space: z along the lane (forward = the way the lane's traffic goes), x across it. The simulator
        // mirrors x into Unity, so the open lane's side is found from the road, not assumed.
        void Works(GameObject go, Npc b)
        {
            float L = b.halfL, W = b.halfW;
            // The open lane: towards the road's middle from the kerb lane, towards the kerb from the inner one.
            float toMid = b.lane == 1 ? 1f : -1f;
            // In local space +x is Unity's right of the heading; the lane offsets grow to the simulator's right,
            // which Unity shows on its left: the road's middle is local -x from the kerb lane.
            float open = -toMid;
            Part(go, Look.Cube, dirt, -open * 0.2f, 0.012f, 0.6f, 2.2f, 0.024f, 2f * L - 4f);
            for (float z = -L + 1.5f; z <= L; z += 2.2f) Cone(go, open * (W - 0.1f), z);
            for (int i = 0; i < 4; i++) Cone(go, Mathf.Lerp(-open * (W + 0.2f), open * (W - 0.1f), i / 3f), -L - 6f + i * 1.8f);
            // The barrier across the closed lane, at its start: three boards, red and white, on two legs.
            for (int i = 0; i < 5; i++)
                Part(go, Look.Cube, i % 2 == 0 ? red : white, -1.0f + i * 0.5f, 0.85f, -L + 0.6f, 0.5f, 0.3f, 0.04f);
            Part(go, Look.Cube, tyre, -1.15f, 0.42f, -L + 0.6f, 0.05f, 0.84f, 0.05f);
            Part(go, Look.Cube, tyre, 1.15f, 0.42f, -L + 0.6f, 0.05f, 0.84f, 0.05f);
            // A flashing lamp on each end of the barrier.
            flashers.Add(Part(go, Look.Sphere, flashOn, -1.15f, 1.12f, -L + 0.6f, 0.16f, 0.16f, 0.16f).GetComponent<Renderer>());
            flashers.Add(Part(go, Look.Sphere, flashOn, 1.15f, 1.12f, -L + 0.6f, 0.16f, 0.16f, 0.16f).GetComponent<Renderer>());
        }

        /// <summary>A white panel van, 5.3 m: the box, a lower cab, dark glass, wheels, four hazard lamps.</summary>
        void Van(GameObject go)
        {
            Part(go, Look.Cube, van, 0f, 1.35f, -0.55f, 1.98f, 1.95f, 3.9f);
            Part(go, Look.Cube, van, 0f, 0.95f, 1.95f, 1.94f, 1.15f, 1.25f);
            Part(go, Look.Cube, glass, 0f, 1.62f, 2.05f, 1.8f, 0.55f, 0.9f);
            Part(go, Look.Cube, glass, 0f, 1.75f, 1.4f, 1.85f, 0.75f, 0.06f);
            foreach (float x in new[] { -0.9f, 0.9f })
                foreach (float z in new[] { -1.7f, 1.75f })
                    Part(go, Look.Cylinder, tyre, x, 0.36f, z, 0.72f, 0.12f, 0.72f).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            // The back: a black bumper, the door seam and handles, tall tail lamps with the amber at their foot, a plate.
            Part(go, Look.Cube, tyre, 0f, 0.42f, -2.55f, 2.0f, 0.26f, 0.14f);
            Part(go, Look.Cube, tyre, 0f, 1.35f, -2.505f, 0.03f, 1.7f, 0.02f);
            Part(go, Look.Cube, tyre, -0.12f, 1.25f, -2.51f, 0.05f, 0.14f, 0.03f);
            Part(go, Look.Cube, tyre, 0.12f, 1.25f, -2.51f, 0.05f, 0.14f, 0.03f);
            Part(go, Look.Cube, white, 0f, 0.42f, -2.625f, 0.52f, 0.12f, 0.01f);
            var tail = Look.Get("Taillight");
            foreach (float x in new[] { -0.9f, 0.9f })
            {
                Part(go, Look.Cube, tail, x, 1.05f, -2.51f, 0.16f, 0.42f, 0.04f);
                flashers.Add(Part(go, Look.Cube, flashOn, x, 0.75f, -2.51f, 0.16f, 0.16f, 0.04f).GetComponent<Renderer>());
                flashers.Add(Part(go, Look.Cube, flashOn, x, 0.95f, 2.59f, 0.18f, 0.1f, 0.04f).GetComponent<Renderer>());
                Part(go, Look.Cube, tyre, x * 1.12f, 1.55f, 1.55f, 0.08f, 0.16f, 0.22f); // mirrors
            }
            // The front: grille and bumper; a darker band where the box meets the cab.
            Part(go, Look.Cube, tyre, 0f, 0.55f, 2.6f, 1.9f, 0.3f, 0.06f);
            Part(go, Look.Cube, glass, 0f, 0.85f, 2.6f, 1.2f, 0.22f, 0.04f);
        }

        /// <summary>Hazard lights and lamps blink together, 0.4 s on, 0.4 s off.</summary>
        public void Sync(float time)
        {
            var m = (time % 0.8f) < 0.4f ? flashOn : flashOff;
            foreach (var r in flashers) if (r.sharedMaterial != m) r.sharedMaterial = m;
        }
    }
}
