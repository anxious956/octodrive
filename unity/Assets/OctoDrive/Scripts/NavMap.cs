// The navigation map: G opens a map of the city over the view. Click a street to send the car there (the
// autopilot finds its own way, at each junction taking the way with the least road left); right-click to let
// it pick places of its own again. The way it will take is drawn in blue, the destination as a red pin.
using UnityEngine;

namespace OctoDrive
{
    public static class NavMap
    {
        const float MARGIN = 40f;

        static Rect Area()
        {
            float size = Mathf.Min(Screen.width, Screen.height) * 0.82f;
            return new Rect((Screen.width - size) / 2f, (Screen.height - size) / 2f, size, size);
        }

        // Seen from above as in the 3D view (simulator x runs the other way to Unity's).
        static Vector2 ToScreen(Rect a, float x, float z)
        {
            float span = World.CITY + 2f * MARGIN;
            return new Vector2(a.x + (1f - (x + MARGIN) / span) * a.width, a.y + (1f - (z + MARGIN) / span) * a.height);
        }

        static Vector2 ToSim(Rect a, Vector2 p)
        {
            float span = World.CITY + 2f * MARGIN;
            return new Vector2((1f - (p.x - a.x) / a.width) * span - MARGIN, (1f - (p.y - a.y) / a.height) * span - MARGIN);
        }

        static void Box(Vector2 c, float w, float h, Color col)
        {
            var old = GUI.color; GUI.color = col;
            GUI.DrawTexture(new Rect(c.x - w / 2f, c.y - h / 2f, w, h), Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>Draws the map and takes clicks on it. Returns true while it is open.</summary>
        public static void Draw(Simulation sim)
        {
            var a = Area();
            float px = a.width / (World.CITY + 2f * MARGIN); // pixels a metre
            Box(a.center, a.width + 12f, a.height + 12f, new Color(0.05f, 0.06f, 0.07f, 0.92f));
            var road = new Color(0.32f, 0.34f, 0.37f);
            for (int k = 0; k < World.N_ROADS; k++)
            {
                var c = ToScreen(a, World.RoadPos(k), World.CITY / 2f);
                Box(c, World.ROAD_W * px, a.height, road);
                c = ToScreen(a, World.CITY / 2f, World.RoadPos(k));
                Box(c, a.width, World.ROAD_W * px, road);
            }
            // The way there.
            var path = sim.NavPath();
            var blue = new Color(0.25f, 0.55f, 1f);
            for (int i = 1; i < path.Count; i++)
            {
                var p = path[i - 1]; var q = path[i];
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(p, q) / 2f));
                for (int j = 0; j <= n; j++) { var m = Vector2.Lerp(p, q, j / (float)n); Box(ToScreen(a, m.x, m.y), 5f, 5f, blue); }
            }
            if (sim.hasDest)
            {
                var d = ToScreen(a, sim.Dest.x, sim.Dest.y);
                Box(d + new Vector2(0f, -9f), 3f, 18f, new Color(0.9f, 0.9f, 0.9f));
                Box(d + new Vector2(0f, -18f), 14f, 14f, new Color(0.95f, 0.2f, 0.2f));
            }
            // The car: a white square with a tick where it points.
            var e = sim.ego; var ep = ToScreen(a, e.x, e.z);
            Box(ep, 11f, 11f, Color.white);
            var tip = ToScreen(a, e.x + Mathf.Sin(e.heading) * 14f, e.z + Mathf.Cos(e.heading) * 14f);
            Box(tip, 6f, 6f, Color.white);

            var style = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.UpperCenter };
            style.normal.textColor = Color.white;
            string what = sim.hasDest ? $"To the red pin: {sim.NavDistance():0} m" : sim.autoDest ? "The car picks places of its own" : "No destination: driving around";
            GUI.Label(new Rect(a.x, a.y - 34f, a.width, 26f), $"{what}   ·   click a street to go there   ·   right-click: the car chooses   ·   G closes", style);

            var ev = Event.current;
            if (ev.type == EventType.MouseDown && a.Contains(ev.mousePosition))
            {
                if (ev.button == 0) { var s = ToSim(a, ev.mousePosition); sim.autoDest = false; sim.SetDestination(s.x, s.y); }
                else { sim.autoDest = true; sim.ClearDestination(); }
                ev.Use();
            }
        }
    }
}
