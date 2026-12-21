using UnityEngine;

namespace OctoDrive
{
    /// <summary>People on bicycles, built from simple shapes: two spoked wheels, a frame, bars and saddle, and a
    /// rider in a bright jersey and helmet leaning over the bars, legs turning the cranks. Animate() spins the
    /// wheels and cranks at the bicycle's speed.</summary>
    public static class Cyclists
    {
        static readonly Color[] Jerseys =
        {
            new Color(0.85f, 0.12f, 0.10f), new Color(0.10f, 0.35f, 0.80f), new Color(0.95f, 0.75f, 0.10f),
            new Color(0.10f, 0.55f, 0.30f), new Color(0.92f, 0.92f, 0.92f), new Color(0.15f, 0.15f, 0.17f),
        };

        const float WHEEL_R = 0.34f, WHEELBASE = 1.05f;

        public static GameObject Build(Transform parent, int look)
        {
            var go = new GameObject("Cyclist");
            go.transform.SetParent(parent, false);
            var tyre = Look.Get("Tyre"); var metal = Look.Get("Chrome");
            var frameMat = Look.Solid("Bike frame " + look % 4, new[] { new Color(0.1f, 0.1f, 0.11f), new Color(0.7f, 0.1f, 0.1f), new Color(0.15f, 0.3f, 0.6f), new Color(0.85f, 0.85f, 0.85f) }[look % 4], 0.6f, 0.4f);
            var jersey = Look.Solid("Jersey " + look % Jerseys.Length, Jerseys[look % Jerseys.Length], 0.3f);
            var shorts = Look.Solid("Cycling shorts", new Color(0.05f, 0.05f, 0.06f), 0.35f);
            var skin = Look.Solid("Rider skin", new Color(0.78f, 0.6f, 0.47f), 0.3f);
            var helmet = Look.Solid("Helmet " + look % 3, new[] { Color.white, new Color(0.1f, 0.1f, 0.1f), new Color(0.9f, 0.35f, 0.1f) }[look % 3], 0.7f);

            foreach (float z in new[] { -WHEELBASE / 2f, WHEELBASE / 2f })
            {
                var wheel = new GameObject(z < 0f ? "Rear wheel" : "Front wheel");
                wheel.transform.SetParent(go.transform, false);
                wheel.transform.localPosition = new Vector3(0f, WHEEL_R, z);
                // The tyre a ring of 16 short pieces (a flat cylinder read as a solid disc), a hub, and spokes as
                // thin bars, so the road shows through and the turning shows.
                const int SEG = 16;
                for (int i = 0; i < SEG; i++)
                {
                    float a = i * 360f / SEG;
                    var seg = Look.Part(wheel, Look.Cube, tyre, Quaternion.Euler(a, 0f, 0f) * new Vector3(0f, WHEEL_R - 0.02f, 0f), new Vector3(0.035f, 0.045f, 2f * Mathf.PI * WHEEL_R / SEG + 0.01f));
                    seg.transform.localRotation = Quaternion.Euler(a, 0f, 0f);
                }
                Look.Part(wheel, Look.Cylinder, metal, Vector3.zero, new Vector3(0.06f, 0.05f, 0.06f)).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                for (int i = 0; i < 4; i++)
                    Look.Part(wheel, Look.Cube, metal, Vector3.zero, new Vector3(0.006f, 2f * WHEEL_R - 0.06f, 0.006f)).transform.localRotation = Quaternion.Euler(i * 45f, 0f, 0f);
            }
            // The frame: down tube, top tube, seat tube, stays, fork; bars and saddle.
            void Tube(Vector3 a, Vector3 b, float w = 0.04f)
            {
                var t = Look.Part(go, Look.Cube, frameMat, (a + b) / 2f, new Vector3(w, w, (b - a).magnitude));
                t.transform.localRotation = Quaternion.LookRotation(b - a);
            }
            Vector3 bb = new Vector3(0f, 0.3f, -0.05f), seat = new Vector3(0f, 0.82f, -0.22f), head = new Vector3(0f, 0.85f, 0.38f);
            Vector3 rear = new Vector3(0f, WHEEL_R, -WHEELBASE / 2f), front = new Vector3(0f, WHEEL_R, WHEELBASE / 2f);
            Tube(bb, head); Tube(seat, head); Tube(bb, seat); Tube(bb, rear, 0.03f); Tube(seat, rear, 0.03f); Tube(head, front, 0.035f);
            Look.Part(go, Look.Cube, tyre, new Vector3(0f, 0.86f, -0.24f), new Vector3(0.12f, 0.05f, 0.26f)); // saddle
            Look.Part(go, Look.Cube, tyre, new Vector3(0f, 0.95f, 0.36f), new Vector3(0.48f, 0.03f, 0.03f)); // bars

            // The rider: hips on the saddle, back leaning forward to the bars, arms down to them, head up.
            var rider = new GameObject("Rider"); rider.transform.SetParent(go.transform, false);
            Look.Part(rider, Look.Cube, shorts, new Vector3(0f, 0.95f, -0.2f), new Vector3(0.3f, 0.18f, 0.24f));
            var torso = Look.Part(rider, Look.Capsule, jersey, new Vector3(0f, 1.18f, -0.02f), new Vector3(0.34f, 0.3f, 0.24f));
            torso.transform.localRotation = Quaternion.Euler(55f, 0f, 0f);
            // Arms from the shoulders down to the grips.
            foreach (float x in new[] { -0.17f, 0.17f })
            {
                var arm = Look.Part(rider, Look.Capsule, jersey, Vector3.zero, new Vector3(0.08f, 0.2f, 0.08f));
                Place(arm.transform, new Vector3(x, 1.3f, 0.12f), new Vector3(x * 1.25f, 0.96f, 0.36f));
                Look.Part(rider, Look.Sphere, skin, new Vector3(x * 1.25f, 0.96f, 0.36f), new Vector3(0.07f, 0.07f, 0.07f)); // hands
            }
            Look.Part(rider, Look.Sphere, skin, new Vector3(0f, 1.42f, 0.24f), new Vector3(0.19f, 0.21f, 0.2f));
            Look.Part(rider, Look.Sphere, helmet, new Vector3(0f, 1.48f, 0.22f), new Vector3(0.23f, 0.15f, 0.29f));

            // Cranks with the legs on them: each leg a thigh from the hip and a shin to its pedal.
            var crank = new GameObject("Crank"); crank.transform.SetParent(go.transform, false);
            crank.transform.localPosition = bb;
            for (int side = 0; side < 2; side++)
            {
                var arm = new GameObject(side == 0 ? "Left pedal" : "Right pedal");
                arm.transform.SetParent(crank.transform, false);
                arm.transform.localPosition = new Vector3(side == 0 ? -0.11f : 0.11f, 0f, 0f);
                Look.Part(arm, Look.Cube, metal, new Vector3(0f, side == 0 ? 0.085f : -0.085f, 0f), new Vector3(0.02f, 0.17f, 0.03f));
            }
            for (int side = 0; side < 2; side++)
            {
                var thigh = Look.Part(go, Look.Capsule, shorts, Vector3.zero, new Vector3(0.11f, 0.22f, 0.11f)); thigh.name = side == 0 ? "Left thigh" : "Right thigh";
                var shin = Look.Part(go, Look.Capsule, skin, Vector3.zero, new Vector3(0.09f, 0.22f, 0.09f)); shin.name = side == 0 ? "Left shin" : "Right shin";
            }
            Animate(go, 0f, 0f);
            return go;
        }

        static readonly Color[] Boxes =
        {
            // Plain, no names on them, and not too bright: orange, red, green, black, a dull yellow.
            new Color(0.78f, 0.36f, 0.08f), new Color(0.62f, 0.1f, 0.1f), new Color(0.16f, 0.42f, 0.2f),
            new Color(0.08f, 0.08f, 0.09f), new Color(0.75f, 0.6f, 0.12f),
        };

        /// <summary>A courier's motorbike (a 125 cc commuter): fat wheels, engine, tank and seat, a rider in a dark
        /// jacket and full-face helmet, and a square delivery box on the back in one of a few plain colours.</summary>
        public static GameObject BuildMoto(Transform parent, int look)
        {
            // A 125 cc courier scooter: small thin wheels, a leg shield and flat floor, the headlight in the handlebar
            // cowl, mirrors on stalks, a seat over the rear body, the square box on a rack. The rider sits upright,
            // feet on the floor, elbows bent, hands on the grips, a full-face helmet with a glossy visor.
            const float R = 0.28f, BASE = 1.32f;
            var go = new GameObject("Motorbike");
            go.transform.SetParent(parent, false);
            var tyre = Look.Get("Tyre"); var metal = Look.Get("Chrome");
            var rimM = Look.Solid("Scooter rim", new Color(0.22f, 0.23f, 0.25f), 0.6f, 0.5f);
            var trim = Look.Solid("Scooter trim", new Color(0.07f, 0.07f, 0.08f), 0.45f);
            var body = Look.Solid("Scooter body " + look % 4, new[] { new Color(0.85f, 0.86f, 0.87f), new Color(0.1f, 0.1f, 0.11f), new Color(0.55f, 0.08f, 0.08f), new Color(0.35f, 0.38f, 0.42f) }[look % 4], 0.75f, 0.25f);
            var jacket = Look.Solid("Courier jacket " + look % 3, new[] { new Color(0.16f, 0.17f, 0.19f), new Color(0.12f, 0.16f, 0.27f), new Color(0.22f, 0.25f, 0.16f) }[look % 3], 0.35f);
            var trousers = Look.Solid("Courier trousers " + look % 2, look % 2 == 0 ? new Color(0.06f, 0.06f, 0.07f) : new Color(0.15f, 0.2f, 0.3f), 0.3f);
            var helmet = Look.Solid("Full helmet " + look % 2, look % 2 == 0 ? new Color(0.05f, 0.05f, 0.06f) : new Color(0.88f, 0.88f, 0.88f), 0.85f);
            var visor = Look.Solid("Visor", new Color(0.03f, 0.04f, 0.05f), 0.98f, 0.6f);
            var boxM = Look.Solid("Delivery box " + look % Boxes.Length, Boxes[look % Boxes.Length], 0.35f);
            foreach (float z in new[] { -BASE / 2f, BASE / 2f })
            {
                var wheel = new GameObject(z < 0f ? "Rear wheel" : "Front wheel");
                wheel.transform.SetParent(go.transform, false);
                wheel.transform.localPosition = new Vector3(0f, R, z);
                const int SEG = 18;
                for (int i = 0; i < SEG; i++)
                {
                    float a = i * 360f / SEG;
                    Look.Part(wheel, Look.Cube, tyre, Quaternion.Euler(a, 0f, 0f) * new Vector3(0f, R - 0.035f, 0f), new Vector3(0.1f, 0.07f, 2f * Mathf.PI * R / SEG + 0.015f)).transform.localRotation = Quaternion.Euler(a, 0f, 0f);
                }
                Look.Part(wheel, Look.Cylinder, rimM, Vector3.zero, new Vector3(0.42f, 0.04f, 0.42f)).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Look.Part(wheel, Look.Cylinder, metal, Vector3.zero, new Vector3(0.1f, 0.06f, 0.1f)).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            void Bar(Material m, Vector3 a, Vector3 b2, float w)
            {
                var t = Look.Part(go, Look.Cube, m, (a + b2) / 2f, new Vector3(w, w, (b2 - a).magnitude));
                t.transform.localRotation = Quaternion.LookRotation(b2 - a);
            }
            // Front: fork legs to the cowl, a fender over the wheel, the apron and leg shield in the body colour.
            foreach (float x in new[] { -0.07f, 0.07f }) Bar(metal, new Vector3(x, R, BASE / 2f), new Vector3(x, 0.95f, 0.5f), 0.04f);
            Look.Part(go, Look.Cube, body, new Vector3(0f, R + 0.33f, BASE / 2f - 0.02f), new Vector3(0.15f, 0.04f, 0.36f)).transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            Look.Part(go, Look.Cube, body, new Vector3(0f, 0.72f, 0.5f), new Vector3(0.38f, 0.62f, 0.14f)).transform.localRotation = Quaternion.Euler(-14f, 0f, 0f); // apron
            Look.Part(go, Look.Cube, trim, new Vector3(0f, 0.72f, 0.42f), new Vector3(0.36f, 0.6f, 0.04f)).transform.localRotation = Quaternion.Euler(-14f, 0f, 0f); // leg shield, inside
            Look.Part(go, Look.Cube, Look.Get("LampOff"), new Vector3(0f, 0.62f, 0.59f), new Vector3(0.14f, 0.06f, 0.02f)).transform.localRotation = Quaternion.Euler(-14f, 0f, 0f); // indicator strip
            // Handlebar cowl with the headlight, the bar (0.68 m), grips and mirrors.
            Look.Part(go, Look.Cube, body, new Vector3(0f, 1.04f, 0.48f), new Vector3(0.42f, 0.13f, 0.22f));
            Look.Part(go, Look.Cube, Look.Get("Headlight"), new Vector3(0f, 1.03f, 0.595f), new Vector3(0.24f, 0.07f, 0.02f));
            Look.Part(go, Look.Cube, trim, new Vector3(0f, 1.09f, 0.42f), new Vector3(0.68f, 0.03f, 0.03f));
            foreach (float x in new[] { -0.3f, 0.3f })
            {
                Look.Part(go, Look.Cylinder, trim, new Vector3(x, 1.09f, 0.42f), new Vector3(0.045f, 0.06f, 0.045f)).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Bar(metal, new Vector3(x * 0.8f, 1.1f, 0.44f), new Vector3(x * 1.05f, 1.3f, 0.46f), 0.015f);
                Look.Part(go, Look.Cube, Look.Get("Glass"), new Vector3(x * 1.05f, 1.33f, 0.46f), new Vector3(0.12f, 0.07f, 0.025f));
            }
            // Floor, rear body, seat, the engine and swing arm on the left, exhaust on the right, tail lamp.
            Look.Part(go, Look.Cube, trim, new Vector3(0f, 0.36f, 0.08f), new Vector3(0.34f, 0.05f, 0.56f));
            Look.Part(go, Look.Cube, body, new Vector3(0f, 0.6f, -0.38f), new Vector3(0.36f, 0.4f, 0.62f));
            Look.Part(go, Look.Cube, body, new Vector3(0f, 0.68f, -0.74f), new Vector3(0.28f, 0.24f, 0.16f));
            Look.Part(go, Look.Cube, trim, new Vector3(0f, 0.84f, -0.3f), new Vector3(0.3f, 0.09f, 0.66f));
            Look.Part(go, Look.Cube, rimM, new Vector3(-0.1f, 0.3f, -0.48f), new Vector3(0.12f, 0.16f, 0.48f));
            Bar(metal, new Vector3(0.13f, 0.27f, -0.25f), new Vector3(0.16f, 0.36f, -0.78f), 0.07f);
            Look.Part(go, Look.Cube, Look.Get("Taillight"), new Vector3(0f, 0.72f, -0.825f), new Vector3(0.16f, 0.05f, 0.02f));
            Look.Part(go, Look.Cube, trim, new Vector3(0f, 0.86f, -0.66f), new Vector3(0.32f, 0.03f, 0.36f)); // rack
            Look.Part(go, Look.Cube, boxM, new Vector3(0f, 1.1f, -0.66f), new Vector3(0.44f, 0.42f, 0.42f));
            Look.Part(go, Look.Cube, Look.Solid("Box lid " + look % Boxes.Length, Boxes[look % Boxes.Length] * 0.8f, 0.4f), new Vector3(0f, 1.32f, -0.66f), new Vector3(0.46f, 0.03f, 0.44f));
            // The rider.
            var rider = new GameObject("Rider"); rider.transform.SetParent(go.transform, false);
            Vector3 hip = new Vector3(0f, 0.95f, -0.28f), neck = new Vector3(0f, 1.47f, -0.2f);
            Look.Part(rider, Look.Cube, trousers, hip + new Vector3(0f, -0.02f, 0f), new Vector3(0.34f, 0.16f, 0.26f));
            var torso = Look.Part(rider, Look.Capsule, jacket, Vector3.zero, new Vector3(0.38f, 1f, 0.26f));
            Place(torso.transform, hip + new Vector3(0f, 0.05f, 0f), neck + new Vector3(0f, -0.05f, 0f));
            foreach (float x in new[] { -1f, 1f })
            {
                Vector3 sh = new Vector3(0.19f * x, 1.4f, -0.18f), el = new Vector3(0.27f * x, 1.18f, 0.06f), hand = new Vector3(0.29f * x, 1.09f, 0.4f);
                Place(Look.Part(rider, Look.Capsule, jacket, Vector3.zero, new Vector3(0.1f, 1f, 0.1f)).transform, sh, el);
                Place(Look.Part(rider, Look.Capsule, jacket, Vector3.zero, new Vector3(0.085f, 1f, 0.085f)).transform, el, hand);
                Look.Part(rider, Look.Sphere, trim, hand, new Vector3(0.08f, 0.08f, 0.1f)); // glove
                Vector3 h = new Vector3(0.11f * x, 0.92f, -0.22f), knee = new Vector3(0.15f * x, 0.92f, 0.16f), foot = new Vector3(0.13f * x, 0.42f, 0.18f);
                Place(Look.Part(rider, Look.Capsule, trousers, Vector3.zero, new Vector3(0.13f, 1f, 0.13f)).transform, h, knee);
                Place(Look.Part(rider, Look.Capsule, trousers, Vector3.zero, new Vector3(0.11f, 1f, 0.11f)).transform, knee, foot);
                Look.Part(rider, Look.Cube, trim, foot + new Vector3(0f, -0.03f, 0.05f), new Vector3(0.1f, 0.07f, 0.24f)); // boot
            }
            Look.Part(rider, Look.Sphere, helmet, new Vector3(0f, 1.66f, -0.17f), new Vector3(0.29f, 0.3f, 0.32f));
            Look.Part(rider, Look.Sphere, visor, new Vector3(0f, 1.67f, -0.06f), new Vector3(0.25f, 0.13f, 0.17f)); // stands proud of the shell
            return go;
        }

        /// <summary>A motorbike's wheels turned on by the distance ridden.</summary>
        public static void AnimateMoto(GameObject moto, float v, float dt)
        {
            float spin = v * dt / 0.3f * Mathf.Rad2Deg;
            moto.transform.Find("Rear wheel").Rotate(spin, 0f, 0f, Space.Self);
            moto.transform.Find("Front wheel").Rotate(spin, 0f, 0f, Space.Self);
        }

        /// <summary>Wheels and cranks turned on by the distance ridden; legs follow the pedals.</summary>
        public static void Animate(GameObject bike, float v, float dt)
        {
            var t = bike.transform;
            float spin = v * dt / WHEEL_R * Mathf.Rad2Deg;
            t.Find("Rear wheel").Rotate(spin, 0f, 0f, Space.Self);
            t.Find("Front wheel").Rotate(spin, 0f, 0f, Space.Self);
            var crank = t.Find("Crank");
            crank.Rotate(spin / 2.6f, 0f, 0f, Space.Self); // the gearing: the cranks turn slower than the wheels
            for (int side = 0; side < 2; side++)
            {
                var pedal = crank.GetChild(side).GetChild(0);
                Vector3 foot = t.InverseTransformPoint(pedal.position + pedal.up * (side == 0 ? 0.085f : -0.085f));
                Vector3 hip = new Vector3(side == 0 ? -0.1f : 0.1f, 0.92f, -0.18f);
                // The knee: forward of the line from hip to foot, so the leg bends the right way.
                Vector3 mid = (hip + foot) / 2f; float half = (foot - hip).magnitude / 2f, bend = Mathf.Sqrt(Mathf.Max(0f, 0.44f * 0.44f - half * half));
                Vector3 along = (foot - hip).normalized, fwd = Vector3.Cross(Vector3.right, along).normalized;
                if (fwd.z < 0f) fwd = -fwd;
                Vector3 knee = mid + fwd * Mathf.Min(bend, 0.2f);
                Place(t.Find(side == 0 ? "Left thigh" : "Right thigh"), hip, knee);
                Place(t.Find(side == 0 ? "Left shin" : "Right shin"), knee, foot);
            }
        }

        static void Place(Transform limb, Vector3 a, Vector3 b)
        {
            limb.localPosition = (a + b) / 2f;
            limb.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            var sc = limb.localScale; sc.y = (b - a).magnitude / 2f; limb.localScale = sc;
        }
    }
}
