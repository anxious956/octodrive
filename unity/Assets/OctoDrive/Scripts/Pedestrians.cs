// People walking up and down the pavements: simple figures, but moving, so the streets are not deserted.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OctoDrive
{
    public class Pedestrians
    {
        class Walker
        {
            public Transform root, legL, legR, armL, armR;
            public Vector3 a, b; // ends of its stretch of pavement, in Unity space
            public float len, speed, phase;
        }

        readonly List<Walker> walkers = new List<Walker>();
        public IEnumerable<Transform> Figures { get { foreach (var w in walkers) yield return w.root; } }
        const float STRIDE = 1.4f; // metres per full step cycle

        static readonly Color[] Tops =
        {
            new Color(0.08f, 0.09f, 0.11f), new Color(0.55f, 0.55f, 0.56f), new Color(0.12f, 0.17f, 0.30f),
            new Color(0.62f, 0.58f, 0.50f), new Color(0.40f, 0.10f, 0.09f), new Color(0.80f, 0.80f, 0.78f),
            new Color(0.22f, 0.30f, 0.24f), new Color(0.30f, 0.22f, 0.16f),
        };
        static readonly Color[] Bottoms =
        {
            new Color(0.06f, 0.07f, 0.09f), new Color(0.13f, 0.17f, 0.28f), new Color(0.30f, 0.28f, 0.25f), new Color(0.18f, 0.18f, 0.19f),
        };
        static readonly Color[] Skins =
        {
            new Color(0.86f, 0.68f, 0.56f), new Color(0.72f, 0.53f, 0.40f), new Color(0.52f, 0.36f, 0.25f), new Color(0.32f, 0.21f, 0.15f),
        };

        public Pedestrians(Transform parent)
        {
            var rnd = new Rng(5153);
            var root = new GameObject("Pedestrians").transform;
            root.SetParent(parent, false);
            var tops = Mats("Coat", Tops); var bottoms = Mats("Trousers", Bottoms); var skins = Mats("Skin", Skins);
            Material Pick(Material[] m) => m[Mathf.FloorToInt(rnd.Next() * m.Length) % m.Length];

            // Between the street trees (1.6 m in from the kerb) and the building fronts (2.5 m or more).
            const float IN = 2.15f, END = 4f;
            for (int i = 0; i < World.N_ROADS - 1; i++)
                for (int j = 0; j < World.N_ROADS - 1; j++)
                {
                    float cx = World.RoadPos(i) + World.HALF + World.BLOCK / 2, cz = World.RoadPos(j) + World.HALF + World.BLOCK / 2;
                    float e = World.BLOCK / 2 - IN, t = World.BLOCK / 2 - END;
                    for (int side = 0; side < 4; side++)
                    {
                        int count = rnd.Next() < 0.3f ? 0 : rnd.Next() < 0.6f ? 1 : 2;
                        for (int n = 0; n < count; n++)
                        {
                            Vector2 a, b;
                            switch (side)
                            {
                                case 0: a = new Vector2(cx - t, cz - e); b = new Vector2(cx + t, cz - e); break;
                                case 1: a = new Vector2(cx - t, cz + e); b = new Vector2(cx + t, cz + e); break;
                                case 2: a = new Vector2(cx - e, cz - t); b = new Vector2(cx - e, cz + t); break;
                                default: a = new Vector2(cx + e, cz - t); b = new Vector2(cx + e, cz + t); break;
                            }
                            // A little off the line, so two on one side do not walk in single file.
                            var off = (side < 2 ? Vector2.up : Vector2.right) * ((rnd.Next() - 0.5f) * 0.5f);
                            var w = new Walker
                            {
                                a = World.ToUnity(a.x + off.x, World.KERB, a.y + off.y),
                                b = World.ToUnity(b.x + off.x, World.KERB, b.y + off.y),
                                speed = 1.1f + rnd.Next() * 0.5f,
                                phase = rnd.Next() * 200f,
                            };
                            w.len = Vector3.Distance(w.a, w.b);
                            Build(w, root, Pick(tops), Pick(bottoms), Pick(skins), 0.92f + rnd.Next() * 0.16f);
                            walkers.Add(w);
                        }
                    }
                }
        }

        static Material[] Mats(string name, Color[] colours)
        {
            var m = new Material[colours.Length];
            for (int i = 0; i < m.Length; i++) m[i] = Look.Solid(name + " " + i, colours[i], 0.2f);
            return m;
        }

        static void Build(Walker w, Transform parent, Material top, Material bottom, Material skin, float height)
        {
            var root = new GameObject("Pedestrian").transform;
            root.SetParent(parent, false);
            root.localScale = Vector3.one * height;
            w.root = root;
            Part(root, Look.Capsule, top, new Vector3(0, 1.24f, 0), new Vector3(0.40f, 0.36f, 0.25f)); // body
            Part(root, Look.Sphere, skin, new Vector3(0, 1.70f, 0), new Vector3(0.21f, 0.24f, 0.22f)); // head
            w.legL = Limb(root, bottom, new Vector3(-0.1f, 0.92f, 0), new Vector3(0.13f, 0.9f, 0.15f));
            w.legR = Limb(root, bottom, new Vector3(0.1f, 0.92f, 0), new Vector3(0.13f, 0.9f, 0.15f));
            w.armL = Limb(root, top, new Vector3(-0.25f, 1.50f, 0), new Vector3(0.09f, 0.62f, 0.10f));
            w.armR = Limb(root, top, new Vector3(0.25f, 1.50f, 0), new Vector3(0.09f, 0.62f, 0.10f));
        }

        /// <summary>A limb hanging from a pivot at the hip or shoulder, so it can swing.</summary>
        static Transform Limb(Transform root, Material mat, Vector3 pivot, Vector3 size)
        {
            var p = new GameObject("Limb").transform;
            p.SetParent(root, false);
            p.localPosition = pivot;
            Part(p, Look.Cube, mat, new Vector3(0, -size.y / 2, 0), size);
            return p;
        }

        static void Part(Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 scale)
        {
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
        }

        /// <summary>Places everyone for sim time t: each walks to the end of its stretch and back.</summary>
        public void Update(float t)
        {
            foreach (var w in walkers)
            {
                float d = t * w.speed + w.phase;
                float lap = Mathf.Repeat(d, 2f * w.len);
                bool back = lap > w.len;
                float along = back ? 2f * w.len - lap : lap;
                var dir = (w.b - w.a) / w.len * (back ? -1f : 1f);
                float swing = Mathf.Sin(d / STRIDE * Mathf.PI * 2f);
                w.root.SetPositionAndRotation(w.a + (w.b - w.a) * (along / w.len) + Vector3.up * Mathf.Abs(swing) * 0.03f,
                                              Quaternion.LookRotation(dir, Vector3.up));
                w.legL.localRotation = Quaternion.Euler(swing * 24f, 0, 0);
                w.legR.localRotation = Quaternion.Euler(-swing * 24f, 0, 0);
                w.armL.localRotation = Quaternion.Euler(-swing * 18f, 0, 0);
                w.armR.localRotation = Quaternion.Euler(swing * 18f, 0, 0);
            }
        }
    }
}
