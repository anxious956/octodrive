using System; using System.Linq; using System.Collections.Generic; using OctoDrive; using UnityEngine;
class P {
  static void Near(Simulation s) {
    foreach (var n in s.traffic.npcs) { float dx = n.x - s.ego.x, dz = n.z - s.ego.z; float nr = Environment.GetEnvironmentVariable("NEARR") is string nrs ? float.Parse(nrs) : 45f; if (dx*dx+dz*dz > nr*nr) continue;
      float ah = dx*Mathf.Sin(s.ego.heading)+dz*Mathf.Cos(s.ego.heading), sd = -dx*Mathf.Cos(s.ego.heading)+dz*Mathf.Sin(s.ego.heading);
      Console.WriteLine($"      npc ahead {ah:0.0} left {sd:0.0} v {n.v:0.0} {n.axis} r{n.road} d{n.dir} lane {n.lane} laneT {n.laneT:0.0} turning {n.turning} turn {n.turn} for {n.plannedFor} waited {n.waited:0} turnWait {n.turnWait:0} h{n.heading:0.00} kind {n.kind} split {n.split:0.0}"); }
    foreach (var b in s.traffic.blockers) { float dx = b.x - s.ego.x, dz = b.z - s.ego.z; if (dx*dx+dz*dz < (Environment.GetEnvironmentVariable("NEARR") is string nb ? float.Parse(nb)*float.Parse(nb) : 1600f)) { float ah = dx*Mathf.Sin(s.ego.heading)+dz*Mathf.Cos(s.ego.heading), sd = -dx*Mathf.Cos(s.ego.heading)+dz*Mathf.Sin(s.ego.heading); Console.WriteLine($"      blk ahead {ah:0.0} left {sd:0.0} kind {b.kind} {b.axis} r{b.road} d{b.dir} lane {b.lane} halfL {b.halfL}"); } }
    if (s.people != null) foreach (var w in s.people.all) { if (!w.active) continue; float dx = w.x - s.ego.x, dz = w.z - s.ego.z; if (dx*dx+dz*dz < 15*15) Console.WriteLine($"      person ({dx:0.0},{dz:0.0}) stopped {w.stopped}"); }
  }
  // Is the ego's box over a crossing on its own road (at a junction, or mid block)? -1 if not.
  static float OnZebra(Simulation s) {
    var R = s.route; float al = R.Along(s.ego.x, s.ego.z), ac = R.Across(s.ego.x, s.ego.z);
    if (Math.Abs(ac - World.RoadPos(R.road)) > World.HALF) return -1;
    if (Math.Abs(Mathf.DeltaAngle(s.ego.heading * Mathf.Rad2Deg, R.Heading() * Mathf.Rad2Deg)) > 25f) return -1;
    float lo = al - World.CAR_HALF_L, hi = al + World.CAR_HALF_L;
    for (int k = 0; k < World.N_ROADS; k++)
      foreach (int sd in new[] { -1, 1 }) { float c = World.RoadPos(k) + sd * World.WALK; if (hi > c - World.WALK_W / 2f && lo < c + World.WALK_W / 2f) return c; }
    for (int sp = 0; sp < World.N_ROADS - 1; sp++) {
      if (!World.MidZebra(R.axis, R.road, sp)) continue; float c = World.ZebraPos(sp);
      if (hi > c - World.ZEBRA_W / 2f && lo < c + World.ZEBRA_W / 2f) return c; }
    return -1;
  }
  // A bus at its stop, the ego coming up in the inner lane; someone steps out in front of the bus without looking
  // when the ego's front is `trig` m short of the bus's front.
  // An ambulance (siren on) comes up 70 m behind the ego mid block at 13 m/s; the ego in either lane, with the day's
  // traffic. Did it get by, how long was it held behind the ego, any crash, and how close.
  // Which single thing, taken away, lets the expert drive on (or the people, or nothing at all).
  static void WhoHolds(Simulation s) {
    var all = s.traffic.everything;
    float a0 = Autopilot.Expert(s.ego, s.route, all, s.time, s.people, s.plan).accel;
    float aP = Autopilot.Expert(s.ego, s.route, all, s.time, null, s.plan).accel;
    float aN = Autopilot.Expert(s.ego, s.route, new List<Npc>(), s.time, null, s.plan).accel;
    Console.WriteLine($"      expert {a0:0.0}, without people {aP:0.0}, with nothing {aN:0.0}");
    foreach (var n in all) {
      if (Mathf.Abs(n.x - s.ego.x) + Mathf.Abs(n.z - s.ego.z) > 60f) continue;
      var l = new List<Npc>(all); l.Remove(n);
      float a = Autopilot.Expert(s.ego, s.route, l, s.time, s.people, s.plan).accel;
      if (a > a0 + 0.5f) {
        Console.WriteLine($"      held by {n.axis} r{n.road} d{n.dir} lane {n.lane} s {n.s:0.0} at ({n.x:0.0},{n.z:0.0}) v {n.v:0.0} kind {n.kind} still {n.still} turning {n.turning} waited {n.waited:0.0} dwell {n.dwell:0.0} turnWait {n.turnWait:0.0}: without it {a:0.0}");
        foreach (var o in all) if (o != n && o.axis == n.axis && o.road == n.road && o.dir == n.dir && (o.s - n.s) * n.dir > 0f && (o.s - n.s) * n.dir < 40f)
          Console.WriteLine($"         ahead of it {(o.s - n.s) * n.dir:0.0} lane {o.lane} laneT {o.laneT:0.0} v {o.v:0.0} kind {o.kind} still {o.still}");
        float ex = s.ego.x - n.x, ez = s.ego.z - n.z; Console.WriteLine($"         ego from it: along {ex * Mathf.Sin(n.heading) + ez * Mathf.Cos(n.heading):0.0} side {-ex * Mathf.Cos(n.heading) + ez * Mathf.Sin(n.heading):0.0}; light at road 4 for it {Signals.State(4, 3, n.axis, s.time)}");
      }
    }
  }
  static void EvTest() {
    Traffic.SirenAlways = true;
    int runs = 0, passed = 0, crashes = 0, noYield = 0, rightPass = 0, rightNear = 0; float heldSum = 0f, heldMax = 0f, kerbSum = 0f, rightGap = 99f;
    float window = Environment.GetEnvironmentVariable("EVJ") != null ? 90f : 50f;
    foreach (int lane in new[] { 0, 1 })
      foreach (uint seed in new uint[] { 3, 17, 29, 41, 53, 67, 71, 83, 97, 101 }) {
        var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
        Axis ax = seed % 2 == 0 ? Axis.NS : Axis.EW; int road = 1 + (int)(seed % 4), dir = seed % 3 == 0 ? -1 : 1;
        int span = 1 + (int)(seed % 3);
        // The ego 36 m into a block at 7 m/s, the ambulance just out of the junction behind it.
        float s0 = dir > 0 ? World.RoadPos(span) + World.HALF + 36f : World.RoadPos(span + 1) - World.HALF - 36f;
        // EVJ: the ego 22 m short of the next junction's stop line instead (no room left to move over).
        if (Environment.GetEnvironmentVariable("EVJ") != null) s0 = dir > 0 ? World.RoadPos(span + 1) - World.STOP_DIST - 22f : World.RoadPos(span) + World.STOP_DIST + 22f;
        s.route = new Route { axis = ax, road = road, dir = dir, lane = lane };
        s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
        var amb = s.traffic.npcs.Find(n => n.Ems && n.ev == 1);
        foreach (var n in s.traffic.npcs) if (n != amb && n.axis == ax && n.road == road && n.dir == dir && Math.Abs(n.s - s0) < 25f) { n.s = s0 + dir * 60f; n.Place(); }
        amb.axis = ax; amb.road = road; amb.dir = dir; amb.lane = 0; amb.laneT = 1f; amb.turning = false; amb.turn = 0; amb.plannedFor = -1; amb.s = s0 - dir * 34f; amb.v = 13f; amb.Place();
        var p = s.route.Point(s0); s.PlaceEgo(p.x, p.y, s.route.Heading(), 7f);
        int c0 = s.crashes; bool got = false; float kerb = 0f;
        for (int k = 0; k < 60 * window && !got; k++) {
          s.Step(1f / 60f);
          float ea = s.route.Along(s.ego.x, s.ego.z);
          if ((amb.s - ea) * dir > 8f && amb.axis == ax && amb.road == road) got = true;
          if (s.sirenBehind < 60f && s.route.lane == 1) kerb += 1f / 60f;
          if (Environment.GetEnvironmentVariable("EVCASE") == $"{lane},{seed}" && k % 120 == 0) {
            var st = s.route.NextStop(ea);
            Console.WriteLine($"   t={s.time:0} ego lane {s.route.lane} v {s.ego.v:0.0} along {ea:0} | amb lane {amb.lane} laneT {amb.laneT:0.0} v {amb.v:0.0} gap {(amb.s - ea) * dir:0.0} waited {amb.waited:0.0} | stop {st.dist:0} {s.route.LightAt(st.cross, s.time)} | plan {s.plan.turn}/{s.plan.active}/{s.plan.go} chg {s.route.Changing} acc {s.lastCommand.accel:0.0} cross {s.CrossingBusy(st.cross >= 0 ? st.cross : 0)}");
            if (s.time > 17f && s.time < 19f) {
              var ev = new List<Npc>(s.traffic.everything); ev.Remove(amb);
              var c1 = Autopilot.Expert(s.ego, s.route, s.traffic.everything, s.time, s.people, s.plan);
              var c2 = Autopilot.Expert(s.ego, s.route, ev, s.time, s.people, s.plan);
              var c3 = Autopilot.Expert(s.ego, s.route, s.traffic.everything, s.time, null, s.plan);
              var c4 = Autopilot.Expert(s.ego, s.route, new List<Npc>(), s.time, null, s.plan);
              var lb = Autopilot.LaneBlocked; Autopilot.LaneBlocked = null;
              var c5 = Autopilot.Expert(s.ego, s.route, new List<Npc>(), s.time, null, s.plan); Autopilot.LaneBlocked = lb;
              var st3 = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z));
              Console.WriteLine($"      expert all {c1.accel:0.0} without amb {c2.accel:0.0} without people {c3.accel:0.0} nothing {c4.accel:0.0} no blockers {c5.accel:0.0} | ego h {s.ego.heading:0.00} route {s.route.axis} r{s.route.road} d{s.route.dir} stop cross {st3.cross} dist {st3.dist:0.0} light {s.route.LightAt(st3.cross, s.time)} t {s.time:0.0}");
              foreach (var b in s.traffic.blockers) if (Mathf.Abs(b.x - s.ego.x) + Mathf.Abs(b.z - s.ego.z) < 60f) Console.WriteLine($"      blocker {b.axis} r{b.road} d{b.dir} lane {b.lane} at {b.x:0.0},{b.z:0.0}");
            }
            Console.WriteLine($"      held: {s.traffic.WhyHeld} egoX {s.ego.x:0.0} egoZ {s.ego.z:0.0} amb {amb.x:0.0},{amb.z:0.0}"); s.traffic.WhyHeld = "";
            foreach (var n in s.traffic.everything) if (n != amb && Mathf.Abs(n.x - s.ego.x) + Mathf.Abs(n.z - s.ego.z) < 25f) Console.WriteLine($"      near {n.axis} r{n.road} d{n.dir} lane {n.lane} at {n.x:0.0},{n.z:0.0} v {n.v:0.0} still {n.still} kind {n.kind} turning {n.turning}");
            foreach (var n in s.traffic.npcs) if (n != amb && n.axis == ax && n.road == road && n.dir == dir && Math.Abs(n.s - amb.s) < 30f) Console.WriteLine($"      npc lane {n.lane} d {(n.s - amb.s) * dir:0.0} v {n.v:0.0} yield {n.yieldEv} kind {n.kind} still {n.still} waited {n.waited:0.0}");
          }
        }
        rightPass += s.evRightPass; rightNear += s.evRightPassNear; rightGap = Math.Min(rightGap, s.evRightGap);
        runs++; if (got) passed++; crashes += s.crashes - c0; noYield += s.evNoYield; heldSum += s.evHeld; heldMax = Math.Max(heldMax, s.evHeld); kerbSum += kerb;
        if (!got || s.crashes > c0 || s.evNoYield > 0 || s.evRightPass > 0) Console.WriteLine($"   EV case lane {lane} seed {seed}: passed {got}, crashes {s.crashes - c0}, held {s.evHeld:0.0} s, no-yield {s.evNoYield}, right pass {s.evRightPass} gap {s.evRightGap:0.0}, ego lane {s.route.lane}, amb lane {amb.lane} v {amb.v:0.0} gap {(amb.s - s.route.Along(s.ego.x, s.ego.z)) * dir:0.0}");
      }
    Console.WriteLine($"EV test: {runs} runs, passed {passed}, crashes {crashes}, no-yield {noYield}, held by ego mean {heldSum / runs:0.0} s max {heldMax:0.0} s, ego in the kerb lane with it behind {kerbSum / runs:0.0} s, passed the ego on its right {rightPass} (in a junction or at a crossing {rightNear}, least room beside {(rightGap > 98f ? "-" : rightGap.ToString("0.0"))} m)");
    Traffic.SirenAlways = false;
  }
  // The cities the bus and animal tests are held in: SEEDS=<a>,<b>,.. (11, 2024 and 5 if not said).
  static uint[] Seeds3() => (Environment.GetEnvironmentVariable("SEEDS") ?? "11,2024,5").Split(',').Select(uint.Parse).ToArray();
  static void BusTest() {
    Traffic.WithBuses = true;
    foreach (float trig in new[] { 30f, 22f, 16f, 12f, 10f, 9f, 8f, 7f, 6f, 4f, 2f })
      foreach (uint seed in Seeds3()) {
        var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
        int si = -1; for (int i = 0; i < s.traffic.busStops.Count; i++) { var c = s.traffic.busStops[i]; if (c.s > 120f && c.s < World.CITY - 120f) { si = i; break; } }
        var st = s.traffic.busStops[si];
        var bus = s.traffic.npcs.Find(n => n.Bus);
        foreach (var n in s.traffic.npcs) if (n != bus && n.axis == st.axis && n.road == st.road && Math.Abs(n.s - st.s) < 120f) { n.s = st.s + 200f * (n.s > st.s ? 1 : -1); n.Place(); }
        bus.axis = st.axis; bus.road = st.road; bus.dir = st.dir; bus.lane = 1; bus.laneT = 1f; bus.s = st.s; bus.v = 0f; bus.dwell = 30f; bus.served = si; bus.still = true; bus.Place();
        s.route = new Route { axis = st.axis, road = st.road, dir = st.dir, lane = 0 };
        s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
        var p = s.route.Point(st.s - st.dir * 38f); s.PlaceEgo(p.x, p.y, s.route.Heading(), 9f);
        bool out_ = false; float vAt = 0, minD = 99f; int c0 = s.crashes;
        for (int k = 0; k < 60 * 14; k++) {
          s.Step(1f / 60f);
          float gap = (st.s + st.dir * bus.halfL - s.route.Along(s.ego.x, s.ego.z)) * st.dir - World.CAR_HALF_L;
          if (!out_ && gap < trig) { s.people.Release(si, false, 0f); out_ = true; vAt = s.ego.v; }
          foreach (var w in s.people.crossers) if (w.busStop == si && w.active) minD = Math.Min(minD, Mathf.Sqrt((w.x - s.ego.x) * (w.x - s.ego.x) + (w.z - s.ego.z) * (w.z - s.ego.z)) - World.CAR_HALF_L);
        }
        Console.WriteLine($"bus test trig {trig,4:0} m seed {seed,5}: ego v at release {vAt:0.0}, crashes {s.crashes - c0} {(s.crashes > c0 ? s.lastCrashWhat + " at " + s.lastCrashSpeed.ToString("0.0") : "")}, closest {minD:0.0} m, touches {s.touches} {s.lastTouchWhat} at {s.lastTouchSpeed:0.0}, ego v end {s.ego.v:0.0}");
      }
  }
  // A dog or a cat runs out in front of the ego (forced, not waiting for a gap) when its front is `trig` m short.
  static void AnimalTest() {
    foreach (int kind in new[] { 2, 1 })
    foreach (float trig in new[] { 40f, 30f, 24f, 18f, 14f, 10f })
      foreach (uint seed in Seeds3()) {
        var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
        s.SetSight(Environment.GetEnvironmentVariable("NIGHT") != null, Environment.GetEnvironmentVariable("RAIN") != null);
        var w = s.people.crossers.Find(x => x.animal == kind && x.road > 0 && x.road < World.N_ROADS - 1);
        if (w == null) { Console.WriteLine("no animal"); continue; }
        foreach (var n in s.traffic.npcs) if (n.axis == w.axis && n.road == w.road && Math.Abs(n.s - w.zp) < 150f) { n.s = w.zp + 250f * (n.s > w.zp ? 1 : -1); n.Place(); }
        foreach (var n in s.traffic.blockers) if (n.axis == w.axis && n.road == w.road && Math.Abs(n.s - w.zp) < 150f) { n.s = w.zp + 250f; n.Place(); }
        // From the side it starts on, so it crosses the ego's lane first: start at a, the ego's kerb lane on that side.
        float across0 = w.axis == Axis.NS ? w.ax : w.az; int dir = across0 < World.RoadPos(w.road) ? 1 : -1;
        s.route = new Route { axis = w.axis, road = w.road, dir = dir, lane = 1 };
        s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
        var p = s.route.Point(w.zp - dir * 90f); s.PlaceEgo(p.x, p.y, s.route.Heading(), 11f);
        w.state = 0; w.timer = -999f; w.wait = 1e9f; w.active = true;
        Signals.GreenFor = w.axis; // a clear run up to it: no red on the way (half the cases never came out)
        foreach (var o in s.people.all) if (o != w && o.axis == w.axis && o.road == w.road && o.crosser) { o.state = 0; o.timer = -999f; o.wait = 1e9f; }
        bool out_ = false; float vAt = 0, minD = 99f; int c0 = s.crashes;
        bool freeze = Environment.GetEnvironmentVariable("FREEZE") != null; float frozenT = -1f;
        for (int k = 0; k < 60 * 14; k++) {
          if (!out_) { w.state = 0; w.timer = -999f; }
          // The worst case: it stops dead in the ego's lane (dogs do), and stays.
          if (freeze && out_ && frozenT < 0f && Math.Abs((w.axis == Axis.NS ? w.x : w.z) - (s.route.axis == Axis.NS ? s.ego.x : s.ego.z)) < 0.4f) frozenT = w.timer;
          if (frozenT >= 0f) w.timer = frozenT;
          if (Environment.GetEnvironmentVariable("FTRACE") != null && out_ && k % 6 == 0 && trig == 10f) Console.WriteLine($"   k {k} ego v {s.ego.v:0.0} along-gap {(w.zp - s.route.Along(s.ego.x, s.ego.z)) * dir - World.CAR_HALF_L:0.0} animal across-off {(w.axis == Axis.NS ? w.x - s.ego.x : w.z - s.ego.z):0.0} state {w.state} timer {w.timer:0.00} frozen {frozenT >= 0f} active {w.active}");
          s.Step(1f / 60f);
          float gap = (w.zp - s.route.Along(s.ego.x, s.ego.z)) * dir - World.CAR_HALF_L;
          if (!out_ && gap < trig) { w.state = 1; w.timer = 0f; out_ = true; vAt = s.ego.v; }
          if (out_ && w.active) minD = Math.Min(minD, Mathf.Sqrt((w.x - s.ego.x) * (w.x - s.ego.x) + (w.z - s.ego.z) * (w.z - s.ego.z)) - World.CAR_HALF_L);
        }
        Signals.GreenFor = null;
        if (!out_) Console.WriteLine($"   not out: ego at {(w.zp - s.route.Along(s.ego.x, s.ego.z)) * dir:0.0} m from it, v {s.ego.v:0.0}, stuck {s.stuckFor:0.0}");
        Console.WriteLine($"animal test {(kind == 1 ? "dog" : "cat")} trig {trig,4:0} m seed {seed,5}: ego v at it {vAt:0.0}, crashes {s.crashes - c0} {(s.crashes > c0 ? s.lastCrashWhat + " at " + s.lastCrashSpeed.ToString("0.0") : "")}, closest {minD:0.0} m, touches {s.touches} {s.lastTouchWhat}");
      }
  }
  static void WhyTurner(Simulation s) {
    foreach (var n in s.traffic.npcs) { if (!n.turning || n.v > 0.1f) continue; float d0 = Mathf.Sqrt((n.x-s.ego.x)*(n.x-s.ego.x)+(n.z-s.ego.z)*(n.z-s.ego.z)); if (d0 > 30f) continue;
      float sin = Mathf.Sin(n.heading), cos = Mathf.Cos(n.heading);
      bool B(float X, float Z) { float dx = X - n.x, dz = Z - n.z, ah = dx * sin + dz * cos, sd = -dx * cos + dz * sin; return ah > 0f && ah < 2f * World.CAR_HALF_L + 2.5f && Math.Abs(sd) < 2.2f; }
      Console.WriteLine($"      turner at ({n.x:0.0},{n.z:0.0}) h{n.heading:0.00} u {n.u:0.00} blocked by ego {B(s.ego.x, s.ego.z)} someoneOnExit {Autopilot.SomeoneOn(n.exitAxis, n.plannedFor, n.exitZp, s.people)}");
      foreach (var o in s.traffic.npcs) if (o != n && B(o.x, o.z)) Console.WriteLine($"        held by npc ({o.x:0.0},{o.z:0.0}) h{o.heading:0.00} v{o.v:0.0} turning {o.turning} kind {o.kind}"); }
  }
  // A child runs out from in front of a parked car, hidden by it until then:  DARTTEST=<n>[,<first>] TDRV=auto|echo|model [PNET=] ./h.exe
  // At 1.5 to 3 m/s, when the ego (kerb lane, 6 to 12 m/s) is 1.2 to 3 s away. "No way": seen too late to stop short at 9 m/s2, 0.1 s after seeing it.
  static void DartTest() {
    Traffic.WithBuses = true; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("DARTTEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 9000;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet(); bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0;
    int hits = 0, noWay = 0, hitsNo = 0, ran = 0; var at = new List<float>(); var rooms = new List<float>();
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
      foreach (var w in s.people.crossers) w.active = false;
      var rnd = new System.Random(c); Axis axis = Axis.NS; int road = 0, dir = 1; float zp = 0f; bool ok = false; float edge = 0f;
      for (int t = 0; t < 4000 && !ok; t++) {
        var o = s.obstacles[rnd.Next(s.obstacles.Count)]; bool ns = o.height > o.width; float len = Mathf.Max(o.width, o.height), wid = Mathf.Min(o.width, o.height);
        if (len < 3.8f || len > 5.6f || wid < 1.6f || wid > 2.3f) continue;
        float cx = ns ? o.center.x : o.center.y, cs = ns ? o.center.y : o.center.x; int rd = 0; for (int k = 1; k < World.N_ROADS; k++) if (Math.Abs(World.RoadPos(k) - cx) < Math.Abs(World.RoadPos(rd) - cx)) rd = k;
        float off = cx - World.RoadPos(rd); if (Math.Abs(off) < World.HALF || Math.Abs(off) > World.HALF + 3f || rd == 0 || rd == World.N_ROADS - 1) continue;
        axis = ns ? Axis.NS : Axis.EW; road = rd; dir = new Route { axis = axis, road = rd, dir = 1, lane = 1 }.LaneCentre() * 1f - 0f > 0f == off > 0f ? 1 : -1;
        zp = cs + dir * (len / 2f + 0.8f); edge = Math.Abs(off) + wid / 2f + 0.3f; float near = 99f; for (int k = 0; k < World.N_ROADS; k++) near = Math.Min(near, Math.Abs(World.RoadPos(k) - zp));
        ok = near > 24f && zp > 60f && zp < World.CITY - 60f && !s.traffic.everything.Any(b => b.still && b.axis == axis && b.road == road && Math.Abs(b.s - zp) < 80f) && Round.CrossOf(axis, road) < 0;
      }
      if (!ok) continue;
      s.route = new Route { axis = axis, road = road, dir = dir, lane = 1 };
      // (The side is checked, not trusted: the kerb lane must be on the parked car's side.)
      var lanePt = s.route.Point(zp); float side = Mathf.Sign((axis == Axis.NS ? lanePt.x : lanePt.y) - World.RoadPos(road));
      s.traffic.npcs.RemoveAll(o => !o.still); s.traffic.everything.RemoveAll(o => !o.still); Signals.GreenFor = axis;
      float v0 = 6f + 6f * (float)rnd.NextDouble(), run = 1.5f + 1.5f * (float)rnd.NextDouble(), tt = 1.2f + 1.8f * (float)rnd.NextDouble();
      s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var p = s.route.Point(zp - dir * 50f); s.PlaceEgo(p.x, p.y, s.route.Heading(), v0);
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      var man = new Walkers.Walker { crosser = true, darter = true, child = true, axis = axis, road = road, zp = zp, junction = -1, speed = run, wait = 999f, state = 1, len = 2f * edge, active = false };
      float r = World.RoadPos(road); if (axis == Axis.NS) { man.ax = r + side * edge; man.az = zp; man.bx = r - side * edge; man.bz = zp; } else { man.ax = zp; man.az = r + side * edge; man.bx = zp; man.bz = r - side * edge; }
      man.x = man.ax; man.z = man.az; s.people.all.Add(man); s.people.crossers.Add(man);
      float least = 99f, hitV = -1f, seenAt = -1f, seenV = 0f, seenD = 0f, t0 = 0f, hardest = 0f; bool put = false;
      for (int f = 0; f < 60 * 25; f++) {
        float left = (zp - s.route.Along(s.ego.x, s.ego.z)) * dir - World.CAR_HALF_L;
        if (!put && left / Mathf.Max(1f, s.ego.v) < tt) { put = true; man.active = true; man.timer = 0f; man.state = 1; t0 = s.time; }
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++; }
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        float vWas = s.ego.v; int tch = s.touches; s.Step(1f / 60f);
        if (!put) continue;
        hardest = Mathf.Min(hardest, s.lastCommand.accel);
        if (seenAt < 0f && s.CanSee(man)) { seenAt = s.time - t0; seenV = s.ego.v; seenD = left; }
        float dx = man.x - s.ego.x, dz = man.z - s.ego.z, sn = Mathf.Sin(s.ego.heading), cs2 = Mathf.Cos(s.ego.heading), on = Mathf.Abs(dx * sn + dz * cs2) - World.CAR_HALF_L, sd = Mathf.Abs(dx * cs2 - dz * sn) - World.CAR_HALF_W;
        float d = Mathf.Sqrt(Mathf.Max(0f, on) * Mathf.Max(0f, on) + Mathf.Max(0f, sd) * Mathf.Max(0f, sd)) - Walkers.RADIUS; least = Mathf.Min(least, d);
        if (dbg && f % 6 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.0} {left:0.0} m short, v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0}; child {Mathf.Abs((axis == Axis.NS ? man.x : man.z) - r):0.0} m from the middle, seen {s.CanSee(man)}, room {d:0.0}"));
        if (d <= 0.02f || s.touches > tch) { hitV = vWas; break; } // (the simulation's own contact too: it pushes the car back off what it hit, so the room never came to nothing)
        if (left < -World.CAR_HALF_L * 2f - 1f || s.time > t0 + 12f || man.state != 1) break;
      }
      if (!put) continue; ran++;
      bool no = seenAt >= 0f && seenV * 0.1f + seenV * seenV / 18f > seenD - 0.3f; if (no) noWay++;
      if (hitV > 0.3f) { hits++; if (no) hitsNo++; at.Add(hitV); } else rooms.Add(least);
      if (hitV > 0.3f || least < 0.5f) Console.WriteLine(FormattableString.Invariant($"DART case {c}: v {v0:0.0} runs {run:0.0} from {tt:0.0} s off; seen after {seenAt:0.0} s, {seenD:0.0} m off at {seenV:0.0} m/s{(no ? " (no way to stop)" : "")}: {(hitV > 0.3f ? $"hit at {hitV:0.0} m/s" : $"room {least:0.0} m")}, {s.time - t0 - seenAt:0.00} s after it showed; hardest braking {hardest:0.0}"));
    }
    Signals.GreenFor = null; rooms.Sort(); at.Sort();
    Console.WriteLine(FormattableString.Invariant($"DARTTEST {drv}: cases {ran} hit {hits} (no way to stop {hitsNo} of {noWay}) | at {(at.Count > 0 ? at.Average() : 0f):0.0} m/s, most {(at.Count > 0 ? at[at.Count - 1] : 0f):0.0}; room least {(rooms.Count > 0 ? rooms[0] : 0f):0.0}, tenth {(rooms.Count > 0 ? rooms[rooms.Count / 10] : 0f):0.0} m"));
  }

  // The car ahead stops dead, staged:  LEADTEST=<n>[,<first>] TDRV=auto|echo|model [PNET=] ./h.exe   (alone)
  // Both at 5 to 13 m/s in one lane between junctions, 1.1 to 2.2 s apart (no less than the autopilot keeps by itself: it has
  // 2 s to settle), then the one ahead brakes at 4 to 9 m/s2 to a stand.
  static void LeadTest() {
    Traffic.WithBuses = true; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("LEADTEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 7000;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet(); bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0; // (for teaching)
    int hits = 0; var at = new List<float>(); var rooms = new List<float>();
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
      foreach (var w in s.people.crossers) w.active = false;
      var rnd = new System.Random(c); Axis axis; int road, k, dir, tries = 0;
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 500 && (Round.CrossOf(axis, road) >= 0 || s.traffic.everything.Any(b => b.still && b.axis == axis && b.road == road && Math.Abs(b.s - World.RoadPos(k)) < 90f)));
      float J = World.RoadPos(k), V = 5f + 8f * (float)rnd.NextDouble(), gapT = 1.1f + 1.1f * (float)rnd.NextDouble(), dec = 4f + 5f * (float)rnd.NextDouble();
      if (Environment.GetEnvironmentVariable("TWIDE") != null) { V = 3f + 11f * (float)rnd.NextDouble(); gapT = 0.7f + 0.4f * (float)rnd.NextDouble(); dec = 7f + 2f * (float)rnd.NextDouble(); } // closer and harder than any taught
      s.route = new Route { axis = axis, road = road, dir = dir, lane = rnd.Next(2) }; s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var car = s.traffic.npcs.First(o => o.kind == 0 && !o.still); s.traffic.npcs.RemoveAll(o => !o.still && o != car); s.traffic.everything.RemoveAll(o => !o.still && o != car);
      // Over the junction before the stretch and on: its light green for them.
      for (float t = s.time; t < s.time + 120f; t += 0.5f) { bool ok = true; for (float u = 0f; u < 8f && ok; u += 0.5f) ok = s.route.LightAt(k, t + u) == OctoDrive.Light.Green; if (ok) { s.time = t; break; } }
      float start = J - dir * 40f; var p = s.route.Point(start); s.PlaceEgo(p.x, p.y, s.route.Heading(), V); Autopilot.PlanTurn(s.plan, s.route, k, 0);
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      float carS = start + dir * (V * gapT + World.CAR_HALF_L + car.halfL + 1f), carV = V, least = 99f, hitV = -1f; int lane = s.route.lane; float t0 = s.time;
      for (int f = 0; f < 60 * 14; f++) {
        if (s.time > t0 + 2f) carV = Mathf.Max(0f, carV - dec / 60f);
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        float vWas = s.ego.v, wasA = car.v; int tch = s.touches; carS += dir * carV / 60f;
        void Pin() { car.axis = axis; car.road = road; car.dir = dir; car.lane = lane; car.laneFrom = -1; car.laneT = 1f; car.turn = 0; car.turning = false; car.plannedFor = -1; car.s = carS; car.v = carV; car.split = 0f; car.pull = 0f; car.Place(); car.braking = s.time > t0 + 2f; }
        Pin();
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) {
            Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++;
          }
        s.Step(1f / 60f); Pin();
        float room = 99f; for (float g = 0f; g < 8f; g += 0.1f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + g, World.CAR_HALF_W, car.x, car.z, car.heading, car.halfL, car.halfW)) { room = g; break; }
        least = Mathf.Min(least, room);
        if (dbg && f % 12 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.0} ego v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0}; car v {carV:0.0}; room {room:0.0}"));
        if (room < 0.05f || s.touches > tch) { hitV = Mathf.Max(0f, vWas - carV); break; } // (the simulation's own contact too: it pushes the car back off what it hit, so the room never came to nothing)
        if (carV <= 0f && s.ego.v < 0.1f) break;
      }
      if (hitV >= 0f) { hits++; at.Add(hitV); } else rooms.Add(least);
      if (hitV >= 0f || least < 0.5f) Console.WriteLine(FormattableString.Invariant($"LEAD case {c}: v {V:0.0} gap {gapT:0.00} s, it braked at {dec:0.0}: {(hitV >= 0f ? $"hit at {hitV:0.0} m/s" : $"room {least:0.0} m")}"));
    }
    rooms.Sort(); at.Sort();
    Console.WriteLine(FormattableString.Invariant($"LEADTEST {drv}: cases {n} hit {hits} | hit at {(at.Count > 0 ? at.Average() : 0f):0.0} m/s, most {(at.Count > 0 ? at[at.Count - 1] : 0f):0.0}; room least {(rooms.Count > 0 ? rooms[0] : 0f):0.0}, tenth {(rooms.Count > 0 ? rooms[rooms.Count / 10] : 0f):0.0}, median {(rooms.Count > 0 ? rooms[rooms.Count / 2] : 0f):0.0} m"));
  }

  // A car from the side at a junction where the ego has green and goes straight on, staged:
  //   SIDETEST=<n>[,<first>] TDRV=auto|echo|model [PNET=] [ACROSS=0: the autopilot as it was] ./h.exe   (alone)
  // "runs": it drives over its red at 6 to 14 m/s and gets to where the two ways cross within 0.9 s of the ego. "stops": the
  // same car brakes for its line at 3 m/s2, as cars do: braking for that one is needless.
  static void SideTest() {
    Traffic.WithBuses = true; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("SIDETEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 6000;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet(); bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0; // (for teaching)
    foreach (bool runs in new[] { true, false }) {
      int nose = 0, flank = 0, hard = 0; var at = new List<float>(); var rooms = new List<float>(); float took = 0f; int done = 0;
      for (int c = first; c < first + n; c++) {
        uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
        foreach (var w in s.people.crossers) w.active = false;
        var rnd = new System.Random(c); Axis axis, other; int road, k, dir, tries = 0;
        do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; other = axis == Axis.NS ? Axis.EW : Axis.NS; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
        while (tries++ < 500 && (Round.On(axis, road, k) || Signals.SideRoad(axis, road, k, out _) || Signals.SideRoad(other, k, road, out _) || Shut(axis, road, World.RoadPos(k), 75f) || Shut(other, k, World.RoadPos(road), 60f)));
        bool Shut(Axis ax, int rd, float mid, float m) { foreach (var b in s.traffic.everything) if (b.still && b.axis == ax && b.road == rd && Math.Abs(b.s - mid) < m) return true; return false; }
        float J = World.RoadPos(k), J2 = World.RoadPos(road), v0 = 5f + 7f * (float)rnd.NextDouble(), V = 6f + 8f * (float)rnd.NextDouble(), off = 1.8f * (float)rnd.NextDouble() - 0.9f; int d2 = rnd.Next(2) * 2 - 1, l2 = rnd.Next(2);
        if (Environment.GetEnvironmentVariable("TWIDE") != null) { v0 = 3f + 10f * (float)rnd.NextDouble(); V = rnd.Next(2) == 0 ? 3.5f + 2.5f * (float)rnd.NextDouble() : 14f + 5f * (float)rnd.NextDouble(); off = 3f * (float)rnd.NextDouble() - 1.5f; } // slower and faster than any taught
        s.route = new Route { axis = axis, road = road, dir = dir, lane = rnd.Next(2) }; s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
        // Only the one car, and the ego's light green for the next 8 s.
        var car = s.traffic.npcs.First(o => o.kind == 0 && !o.still); s.traffic.npcs.RemoveAll(o => !o.still && o != car); s.traffic.everything.RemoveAll(o => !o.still && o != car);
        for (float t = s.time; t < s.time + 120f; t += 0.5f) { bool ok = true; for (float u = 0f; u < 8f && ok; u += 0.5f) ok = s.route.LightAt(k, t + u) == OctoDrive.Light.Green; if (ok) { s.time = t; break; } }
        var r2 = new Route { axis = other, road = k, dir = d2, lane = l2 };
        var p = s.route.Point(J - dir * 50f); s.PlaceEgo(p.x, p.y, s.route.Heading(), v0); Autopilot.PlanTurn(s.plan, s.route, k, 0);
        s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
        var a2 = r2.Point(J2); float crossAt = axis == Axis.NS ? a2.y : a2.x; // where, along the ego's road, that car's lane lies
        float carS = 0f, carV = 0f, least = 99f, hitV = -1f, hardest = 0f, lineNose = J2 - d2 * (World.STOP_DIST + 1f), began = -1f; bool put = false, inFront = false; float started = s.time;
        for (int f = 0; f < 60 * 25; f++) {
          float along = s.route.Along(s.ego.x, s.ego.z), left = (crossAt - along) * dir;
          float laneAt = other == Axis.NS ? s.ego.z : s.ego.x;
          // (When it gets there speeding up at 1.8 m/s2 to 12, as it does with nobody coming.)
          float eta = 0f; for (float g = left, u = Mathf.Max(1f, s.ego.v); g > 0f && eta < 9f; eta += 0.05f) { g -= u * 0.05f; u = Mathf.Min(12f, u + 0.09f); }
          if (!put && eta < 3f) { put = true; began = s.time; carS = laneAt - d2 * V * (eta + off); carV = V; }
          if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
          float vWas = s.ego.v; int tch = s.touches; if (!put) { carS = J2 - d2 * 400f; carV = 0f; }
          if (put) { if (!runs) { float toLine = (lineNose - carS) * d2 - car.halfL; carV = Mathf.Min(carV, Mathf.Sqrt(6f * Mathf.Max(0f, toLine))); } carS += d2 * carV / 60f; }
          void Pin() { car.axis = other; car.road = k; car.dir = d2; car.lane = l2; car.laneFrom = -1; car.laneT = 1f; car.turn = 0; car.turning = false; car.plannedFor = -1; car.s = carS; car.v = carV; car.split = 0f; car.pull = 0f; car.Place(); }
          Pin();
          if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) {
            Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++;
          }
          s.Step(1f / 60f); Pin();
          if (!put) continue;
          if (left > 0f) hardest = Mathf.Min(hardest, s.lastCommand.accel); // (past it, it brakes for what comes next)
          float room = 99f; for (float g = 0f; g < 6f; g += 0.1f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + g, World.CAR_HALF_W + g, car.x, car.z, car.heading, car.halfL, car.halfW)) { room = g; break; }
          least = Mathf.Min(least, room);
          if (dbg && f % 6 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - began:0.0} ego {left:0.0} m short, v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0} by {(Autopilot.AcrossBy != null)}; car {(laneAt - carS) * d2:0.0} m short, v {carV:0.0}; room {room:0.0}"));
          if (room < 0.05f || s.touches > tch) { hitV = vWas; inFront = (car.x - s.ego.x) * Mathf.Sin(s.ego.heading) + (car.z - s.ego.z) * Mathf.Cos(s.ego.heading) > 1f; break; }
          if (left < -8f || s.time > began + 14f) break;
        }
        if (hitV >= 0f) { if (inFront) { nose++; at.Add(hitV); } else flank++; } else { rooms.Add(least); done++; took += s.time - began; }
        if (hardest < -2.5f) hard++;
        if (hitV >= 0f || Environment.GetEnvironmentVariable("SCASES") != null) Console.WriteLine(FormattableString.Invariant($"SIDE case {(runs ? "runs" : "stops")} {c}: ego {v0:0.0} car {V:0.0} off {off:0.00} s, {(hitV >= 0f ? (inFront ? "ran into it" : "it ran into us") + $" at {hitV:0.0} m/s" : $"room {least:0.0} m")}, braked {-hardest:0.0}"));
      }
      rooms.Sort(); at.Sort();
      Console.WriteLine(FormattableString.Invariant($"SIDETEST {drv} {(runs ? "runs" : "stops")}: cases {n} ran_into_it {nose} it_ran_into_us {flank} braked_hard {hard} | hit at {(at.Count > 0 ? at.Average() : 0f):0.0} m/s, most {(at.Count > 0 ? at[at.Count - 1] : 0f):0.0}; room least {(rooms.Count > 0 ? rooms[0] : 0f):0.0}, tenth {(rooms.Count > 0 ? rooms[rooms.Count / 10] : 0f):0.0} m; {(done > 0 ? took / done : 0f):0.0} s across"));
    }
  }

  // Through each junction with no lights from its side road, both ways, straight on, in normal traffic: the
  // full stop at DUR, the wait, crashes, and anything on the main road under 2 s from it as the ego went in.
  // Turns with someone put on the crossing the turn ends over, too seldom met in ordinary drives to measure:
  //   TURNTEST=<n a side>[,<first>] TDRV=auto|echo|model [PNET=<weights>] ./h.exe   (alone: no safety driver)
  // The car comes up to a lit junction at 8 m/s; 0 to 1 s after its turn begins someone is anywhere in the first 70% of
  // the way across, either way, at 1 to 1.6 m/s, but never later than it can still stop for them at 2.5 m/s2 (TPOP=1: at
  // that moment all the same, also right in front of it: how fast it hits them, and how hard it braked, are the measure).
  // TWIDE=1: what the staged turns taught from (TREC) never have: 5 to 11 m/s, people at 0.7 to 2.2 m/s, two of them in
  // half the cases, junctions with no lights too. TROUND=1: at the roundabout. The same cases for every driver.
  static void TurnTest() {
    Traffic.WithBuses = true; Walkers.WithAnimals = true; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("TURNTEST").Split(','); bool pop = Environment.GetEnvironmentVariable("TPOP") != null, wide = Environment.GetEnvironmentVariable("TWIDE") != null, ring = Environment.GetEnvironmentVariable("TROUND") != null; int each = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 5000;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet();
    // TREC=<file>: recorded too, as PLAN does (rows for teaching; from other cases than those it is measured on).
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0;
    foreach (int side in new[] { -1, 1 }) {
      int through = 0, met = 0, touched = 0, crashed = 0, close = 0; var rooms = new List<float>(); var lates = new List<float>(); var hits = new List<float>(); float took = 0f;
      for (int c = first; c < first + each; c++) {
        uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
        var rnd = new System.Random(c * 2 + (side > 0 ? 1 : 0)); Axis axis; int road, k, dir, tries = 0;
        do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; if (ring) { road = axis == Axis.NS ? Round.I : Round.J; k = Round.CrossOf(axis, road); } }
        while (ring ? tries++ < 60 && (Shut(axis, road, dir, World.RoadPos(k) - 62f * dir, 62f) || Shut(axis == Axis.NS ? Axis.EW : Axis.NS, k, 1, World.RoadPos(road) - 40f, 80f) || Shut(axis == Axis.NS ? Axis.EW : Axis.NS, k, -1, World.RoadPos(road) + 40f, 80f)) : Round.On(axis, road, k) || Signals.SideRoad(axis, road, k, out _) || Signals.SideRoad(axis == Axis.NS ? Axis.EW : Axis.NS, k, road, out _) && !wide || Shut(axis, road, dir, World.RoadPos(k) - 62f * dir, 62f) || Shut(axis == Axis.NS ? Axis.EW : Axis.NS, k, 1, World.RoadPos(road) - 40f, 80f) || Shut(axis == Axis.NS ? Axis.EW : Axis.NS, k, -1, World.RoadPos(road) + 40f, 80f));
        // (Nothing dug up, parked or stopping on the way there or just past the turn: put 8 m/s fast right behind roadworks, any driver hits them.)
        bool Shut(Axis ax, int rd, int dr, float from, float metres) {
          foreach (var b in s.traffic.blockers) if (b.axis == ax && b.road == rd && b.dir == dr && (b.s - from) * dr > -8f && (b.s - from) * dr < metres) return true;
          foreach (var n in s.traffic.npcs) if (n.still && n.axis == ax && n.road == rd && n.dir == dr && (n.s - from) * dr > -8f && (n.s - from) * dr < metres) return true;
          return false;
        }
        float walk = 1f + 0.6f * (float)rnd.NextDouble(), at = 0.7f * (float)rnd.NextDouble(), after = (float)rnd.NextDouble(); int way = rnd.Next(2) * 2 + 1;
        float speed0 = 8f; bool two = false; if (wide) { speed0 = 5f + 6f * (float)rnd.NextDouble(); walk = 0.7f + 1.5f * (float)rnd.NextDouble(); two = rnd.Next(2) == 0; }
        float hitV = -1f, hardest = 0f, vWas = 0f, room0 = 99f, v0 = 0f, putAt = -1f, brakedAt = -1f, stoppedAt = -1f, bodyT = 0f;
        s.route = new Route { axis = axis, road = road, dir = dir, lane = side < 0 && !ring ? 0 : 1 };
        s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
        float J = World.RoadPos(k);
        foreach (var n in s.traffic.npcs) if (!n.still && n.axis == axis && n.road == road && n.dir == dir && Math.Abs(n.s - (J - dir * 45f)) < 15f) { n.s -= 40f * dir; n.Place(); }
        var p = s.route.Point(J - dir * 45f); s.PlaceEgo(p.x, p.y, s.route.Heading(), speed0);
        Autopilot.PlanTurn(s.plan, s.route, k, side);
        s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
        int t0 = s.touches, c0 = s.crashes, turns0 = s.turnsTaken; float began = -1f, least = 99f, late = 0f; bool put = false, fast = false; Walkers.Walker man = null; var men = new List<Walkers.Walker>();
        for (int f = 0; f < 60 * 90 && s.turnsTaken == turns0 && !(rec != null && s.crashes > c0); f++) {
          if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) {
            Scene.Features(s, feats); foreach (float x in feats) bw.Write(x); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++;
          }
          if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
          vWas = s.ego.v; int tWas = s.touches;
          s.Step(1f / 60f);
          if (put && putAt < 0f) { putAt = s.time; v0 = vWas; }
          if (put && Autopilot.HeldBy != null) bodyT += 1f / 60f;
          if (put && brakedAt < 0f && s.lastCommand.accel < -4f) brakedAt = s.time;
          if (put && stoppedAt < 0f && s.ego.v < 0.3f) stoppedAt = s.time;
          if (put) { hardest = Mathf.Min(hardest, s.lastCommand.accel); if (hitV < 0f && s.touches > tWas && s.lastTouchWhat == "a person") hitV = vWas; }
          if (began < 0f && s.plan.active) began = s.time;
          if (began >= 0f && !put && s.plan.active && (s.time >= began + after || !pop && Autopilot.ToExitCrossing(s.plan, s.ego.x, s.ego.z) < s.ego.v * s.ego.v / 5f + 2.5f)) {
            put = true; var nx = s.plan.next; float zp = s.plan.exitZp, r = World.RoadPos(nx.road), e = World.HALF + 1.2f;
            foreach (var w in s.people.crossers) if (w.axis == nx.axis && w.road == nx.road && Math.Abs(w.zp - zp) < 1.2f) w.active = false;
            for (int m = 0; m < (two ? 2 : 1); m++) {
              var w1 = new Walkers.Walker { crosser = true, axis = nx.axis, road = nx.road, zp = zp, junction = road, speed = walk, wait = 999f, state = m == 0 ? way : 4 - way, len = 2f * e };
              if (nx.axis == Axis.NS) { w1.ax = r - e; w1.az = zp; w1.bx = r + e; w1.bz = zp; } else { w1.ax = zp; w1.az = r - e; w1.bx = zp; w1.bz = r + e; }
              w1.timer = at * w1.len / walk; float g0 = w1.state == 1 ? at : 1f - at; w1.x = Mathf.Lerp(w1.ax, w1.bx, g0); w1.z = Mathf.Lerp(w1.az, w1.bz, g0);
              s.people.all.Add(w1); s.people.crossers.Add(w1); men.Add(w1); man = w1;
            }
          }
          if (Environment.GetEnvironmentVariable("TDBG") != null && !s.plan.active && f % 60 == 0 && f < 1500) Console.WriteLine(FormattableString.Invariant($"   before t={s.time:0.0} {(J - s.route.Along(s.ego.x, s.ego.z)) * dir:0.0} m to the middle, v {s.ego.v:0.0} lane {s.route.lane} changing {s.route.Changing} plan {s.plan.turn} at {s.plan.at} go {s.plan.go} waited {s.plan.waited:0.0} light {s.route.LightAt(k, s.time)} expert {s.expertCommand.accel:0.0} reverse {s.expertCommand.reverse}"));
          if (Environment.GetEnvironmentVariable("TDBG") != null && f == 0) foreach (var n in s.traffic.everything) { float on = ((s.route.axis == Axis.NS ? n.z : n.x) - s.route.Along(s.ego.x, s.ego.z)) * dir, off = Mathf.Abs((s.route.axis == Axis.NS ? n.x : n.z) - World.RoadPos(road)); if (on > 0f && on < 60f && off < World.HALF) Console.WriteLine(FormattableString.Invariant($"   on its road: kind {n.kind} still {n.still} {on:0.0} m ahead, dir {n.dir} lane {n.lane} at ({n.x:0.0},{n.z:0.0}) v {n.V:0.0}")); }
          if (Environment.GetEnvironmentVariable("TDBG") != null && s.plan.active && f % 12 == 0) {
            Console.WriteLine(FormattableString.Invariant($"   t={s.time:0.0} ego ({s.ego.x:0.0},{s.ego.z:0.0}) h {s.ego.heading * Mathf.Rad2Deg:0} v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0} touches {s.touches - t0} crashes {s.crashes - c0} man {(man == null ? "-" : $"({man.x:0.0},{man.z:0.0}) state {man.state} wait {man.carWait:0.0}")}"));
            if (man != null) { // how far off the path of its middle they are, and how far on
              float bd = 99f, on = 0f; for (float d = 0f; d < 15f; d += 0.25f) { Scene.Way(s, d, out float wx, out float wz, out _); float q0 = Mathf.Sqrt((wx - man.x) * (wx - man.x) + (wz - man.z) * (wz - man.z)); if (q0 < bd) { bd = q0; on = d; } }
              Console.WriteLine(FormattableString.Invariant($"      path: they are {bd:0.00} m off it, {on:0.0} m on; its end ({s.plan.p2.x:0.0},{s.plan.p2.y:0.0}); stopped {man.stopped}"));
            }
            foreach (var n in s.traffic.everything) if (Math.Abs(n.x - s.ego.x) < 9f && Math.Abs(n.z - s.ego.z) < 9f) Console.WriteLine(FormattableString.Invariant($"      near: kind {n.kind} ({n.x:0.0},{n.z:0.0}) h {n.heading * Mathf.Rad2Deg:0} v {n.v:0.0} still {n.still} turning {n.turning}"));
          }
          if (man == null) continue;
          foreach (var mn in men) if (mn.OnCrossing && s.plan.active) {
            float sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading), dx = mn.x - s.ego.x, dz = mn.z - s.ego.z;
            float a0 = Mathf.Max(0f, Mathf.Abs(dx * sn + dz * cs) - s.egoHalfL), b0 = Mathf.Max(0f, Mathf.Abs(dx * cs - dz * sn) - s.egoHalfW), d = Mathf.Sqrt(a0 * a0 + b0 * b0);
            if (room0 > 98f) room0 = d; least = Mathf.Min(least, d); if (d < 1.5f && s.ego.v > 3f) fast = true;
          }
          if (s.plan.active && s.ego.v < 0.3f && s.expertCommand.accel > 0.3f) late += 1f / 60f;
          else if (late > 0f) { lates.Add(late); late = 0f; }
        }
        if (man == null) Console.WriteLine(FormattableString.Invariant($"   TURN never {(side < 0 ? "left" : "right")} {c}: after {s.time:0} s, {axis} r{road} d{dir} at {k}, {(J - s.route.Along(s.ego.x, s.ego.z)) * dir:0.0} m before the junction's middle on {s.route.axis} r{s.route.road} lane {s.route.lane} v {s.ego.v:0.0}, plan turn {s.plan.turn} at {s.plan.at} waited {s.plan.waited:0} go {s.plan.go}, light {s.route.LightAt(k, s.time)}, touched {(s.touches > t0 ? s.lastTouchWhat : "nothing")}"));
        else if (least < 1f) Console.WriteLine(FormattableString.Invariant($"   TURN close {(side < 0 ? "left" : "right")} {c}: they appeared {room0:0.00} m off at {v0:0.0} m/s (to stop at 9 m/s2: {v0 * v0 / 18f:0.00} m), over 4 m/s2 after {(brakedAt < 0f ? -1f : brakedAt - putAt):0.00} s, stood after {(stoppedAt < 0f ? -1f : stoppedAt - putAt):0.00} s, least room {least:0.00} m; braked for the look at its body {bodyT:0.00} s"));
        if (s.turnsTaken > turns0) { through++; took += s.time - began; }
        if (man != null) { met++; rooms.Add(least); } if (hitV >= 0f) hits.Add(hitV);
        if (s.touches > t0) touched++; if (s.crashes > c0) crashed++; if (fast) close++;
        if (s.touches > t0 || s.crashes > c0 || fast || s.turnsTaken == turns0 && man != null) Console.WriteLine(FormattableString.Invariant($"   TURN case {(side < 0 ? "left" : "right")} {c}: through {s.turnsTaken > turns0}, touches {s.touches - t0}, crashes {s.crashes - c0}, over 3 m/s within 1.5 m {fast}, least room {least:0.00} m, hit at {hitV:0.0} m/s, braked at most {-hardest:0.0}, touched {(s.touches > t0 ? s.lastTouchWhat : "nothing")}"));
      }
      if (bw != null) Console.WriteLine($"TREC {rows} rows of {Scene.N}+3 to {rec}");
      rooms.Sort(); lates.Sort();
      Console.WriteLine(FormattableString.Invariant($"TURNTEST {drv} {(side < 0 ? "left" : "right")}: cases {each} through {through} met {met} touched {touched} crashed {crashed} fast {close} | took {(through > 0 ? took / through : 0f):0.0} s, least room {(rooms.Count > 0 ? rooms[0] : 0f):0.00} m, tenth {(rooms.Count > 0 ? rooms[rooms.Count / 10] : 0f):0.00} m"));
      Console.WriteLine($"TROOM {drv} {(side < 0 ? "left" : "right")} {string.Join(" ", rooms.Select(x => FormattableString.Invariant($"{x:0.00}")))}");
      Console.WriteLine($"THIT {drv} {(side < 0 ? "left" : "right")} {string.Join(" ", hits.Select(x => FormattableString.Invariant($"{x:0.0}")))}");
      Console.WriteLine($"TLATE {drv} {(side < 0 ? "left" : "right")} {string.Join(" ", lates.Select(x => FormattableString.Invariant($"{x:0.00}")))}");
    }
  }

  static void DurTest() {
    Traffic.WithBuses = true; Walkers.WithAnimals = true;
    int rer = 0; int runs = 0, crashes = 0, through = 0, durRuns = 0, prio = 0, stops = 0, creeps = 0; float waitSum = 0f, waitMax = 0f;
    // YIELDRUNS=<n>[,<first>]: only the YOL VER junctions, n drives each way. (Ten of the forty are at one: too few to
    // show a fault that comes once in a hundred.)
    uint[] dseeds = { 3, 17, 29, 41, 53 }; string yr = Environment.GetEnvironmentVariable("YIELDRUNS");
    if (yr != null) { var q = yr.Split(','); dseeds = Enumerable.Range(q.Length > 1 ? int.Parse(q[1]) : 100, int.Parse(q[0])).Select(x => (uint)x).ToArray(); }
    foreach (var u in Signals.UNLIT)
      foreach (int dir in new[] { 1, -1 })
        foreach (uint seed in dseeds) {
          if (yr != null && u.dur) break;
          string only = Environment.GetEnvironmentVariable("DURCASE");
          if (only != null && only != $"{u.i},{u.j},{dir},{seed}") continue;
          var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
          s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
          if (Environment.GetEnvironmentVariable("NIGHT") != null || Environment.GetEnvironmentVariable("RAIN") != null) s.SetSight(Environment.GetEnvironmentVariable("NIGHT") != null, Environment.GetEnvironmentVariable("RAIN") != null);
          Axis minor = u.major == Axis.NS ? Axis.EW : Axis.NS;
          int road = minor == Axis.EW ? u.j : u.i, cross = minor == Axis.EW ? u.i : u.j;
          float J = World.RoadPos(cross);
          int lane = 1;
          foreach (var bl in s.traffic.blockers) if (bl.axis == minor && bl.road == road && bl.dir == dir && bl.lane == 1 && (J - bl.s) * dir > 0f && (J - bl.s) * dir < 70f) lane = 0;
          s.route = new Route { axis = minor, road = road, dir = dir, lane = lane };
          s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
          foreach (var n in s.traffic.npcs) if (!n.still && n.axis == minor && n.road == road && n.dir == dir && Math.Abs(n.s - (J - dir * 50f)) < 15f) { n.s -= 40f * dir; n.Place(); }
          var p = s.route.Point(J - dir * 50f); s.PlaceEgo(p.x, p.y, s.route.Heading(), 8f);
          int c0 = s.crashes; float stood = 0f; bool past = false;
          for (int k = 0; k < 60 * 60 && !past; k++) {
            s.Step(1f / 60f);
            float d = (J - s.route.Along(s.ego.x, s.ego.z)) * dir;
            if (d < 30f && d > World.HALF && s.ego.v < 0.3f) { stood += 1f / 60f; if (Environment.GetEnvironmentVariable("DURWHY") != null && Math.Abs(stood - 25f) < 0.01f) { Console.WriteLine($"   at 25 s: d {d:0.0} stops {s.durStops} go {Signals.EgoGoI},{Signals.EgoGoJ} held by {s.traffic.WhyHeld}"); Near(s); } }
            if (d < -(World.HALF + 6f) || s.turnsTaken > 0) past = true; // through, or turned right out of it
            if (Environment.GetEnvironmentVariable("DBG") is string dbg && k % 6 == 0 && s.time > float.Parse(dbg) && s.time < float.Parse(dbg) + 4f)
            {
                Console.WriteLine($"  dbg t={s.time:0.00} ego d {d:0.0} v {s.ego.v:0.0} go {Signals.EgoGoI},{Signals.EgoGoJ} why {s.traffic.WhyHeld}");
                foreach (var o in s.traffic.npcs)
                {
                    if (o.still && !o.Bus) continue;
                    float dx = o.x - World.RoadPos(u.i), dz = o.z - World.RoadPos(u.j);
                    if (Math.Abs(dx) > 50f || Math.Abs(dz) > 50f) continue;
                    var vw = Autopilot.View != null ? Autopilot.View(o) : null;
                    Console.WriteLine($"     {o.axis} r{o.road} d{o.dir} k{o.kind} rel ({dx:0.0},{dz:0.0}) v {o.v:0.0} standT {o.standT:0.0} turning {o.turning} | view {(vw == null ? "none" : $"({vw.X - World.RoadPos(u.i):0.0},{vw.Z - World.RoadPos(u.j):0.0}) v {vw.V:0.0}")}");
                }
            }
            if (only != null && k % 15 == 0 && s.traffic.WhyHeld.StartsWith("unseen")) foreach (var ph in s.traffic.egoUnseen) Blockers(s, ph.x, ph.z);
            if (only != null && k % 15 == 0) { Console.WriteLine($" t={s.time:0} d {d:0.0} v {s.ego.v:0.0} lane {s.route.lane} cmd {s.lastCommand.accel:0.0} rev {s.lastCommand.reverse} go {Signals.EgoGoI},{Signals.EgoGoJ} stops {s.durStops} runs {s.durRuns} crashes {s.crashes - c0} held {s.traffic.WhyHeld}"); s.traffic.WhyHeld = ""; if (Environment.GetEnvironmentVariable("TNEAR") != null) Near(s); }
          }
          runs++; if (past) through++; rer += s.reroutes; crashes += s.crashes - c0; durRuns += s.durRuns; prio += s.priorityRuns; stops += s.durStops; creeps += s.creeps;
          waitSum += stood; waitMax = Math.Max(waitMax, stood);
          if (!past || s.crashes > c0 || s.durRuns > 0) Console.WriteLine($"   (DUR runs {s.durRuns})"); if (!past || s.crashes > c0 || s.durRuns > 0 || s.priorityRuns > 0) Console.WriteLine($"   DUR case ({u.i},{u.j}) dir {dir} seed {seed}: through {past}, crashes {s.crashes - c0}, stood {stood:0.0} s, prio {s.priorityRuns}, hit {s.lastCrashWhat} at {s.lastCrashSpeed:0.0} m/s");
        }
    Console.WriteLine($"DUR test: {runs} runs, {through} through, crashes {crashes}, full stops {stops}, DUR runs {durRuns}, priority runs {prio}, crept to look {creeps}, turned right instead {rer}, waited mean {waitSum / runs:0.0} s, max {waitMax:0.0} s");
  }

  // A side road's car (the ego) has waited 25 s at DUR; a slow main-road car stops to let it out (every time,
  // here), and a car at 45 km/h comes along the other lane, or the other way, that does not. The ego must still
  // see it: crashes 0. Offsets of the fast car from the slow one, both ways.
  static void CourtesyTest() {
    Traffic.CourtesyShare = 1f;
    int runs = 0, crashes = 0, out_ = 0, stopped = 0, inFront = 0;
    foreach (var u in Signals.UNLIT)
      foreach (int sdir in new[] { 1, -1 })
        foreach (int mdir in new[] { 1, -1 })
          foreach (string fast in new[] { "next lane", "other way" })
            foreach (float off in new[] { -40f, -25f, -12f, 0f, 10f }) {
              uint seed = 7;
              string cc = Environment.GetEnvironmentVariable("CCASE");
              if (cc != null && cc != $"{u.i},{u.j},{sdir},{mdir},{fast},{off}") continue;
              var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
              s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
              Axis minor = u.major == Axis.NS ? Axis.EW : Axis.NS;
              int side = minor == Axis.EW ? u.j : u.i, cross = minor == Axis.EW ? u.i : u.j;
              int mroad = u.major == Axis.NS ? u.i : u.j, mcross = u.major == Axis.NS ? u.j : u.i;
              float J = World.RoadPos(cross), JM = World.RoadPos(mcross);
              // Clear both roads near the junction, then the two cars.
              foreach (var n in s.traffic.npcs) {
                if (n.still) continue;
                float along = n.axis == u.major && n.road == mroad ? n.s - JM : n.axis == minor && n.road == side ? n.s - J : 999f;
                if (Math.Abs(along) < 160f) { n.s += along > 0 ? 300f : -300f; n.Place(); }
              }
              foreach (var o in s.people.all) if (o.crosser) { o.state = 0; o.timer = -999f; o.wait = 1e9f; } // nobody on the crossings
              var cars = s.traffic.npcs.FindAll(n => !n.still && !n.Bus && !n.Moto && n.kind == 0);
              Npc slow = cars[0], quick = cars[1];
              void Put(Npc n, int dir, int lane, float sAt, float v) {
                n.axis = u.major; n.road = mroad; n.dir = dir; n.lane = lane; n.laneT = 1f; n.laneFrom = -1; n.s = sAt; n.v = v; n.vmax = Math.Max(v, 11f);
                n.turn = 0; n.plannedFor = -1; n.turning = false; n.goAt = -1; n.courtesyAt = -1; n.courtesySeen = -1; n.Place();
              }
              float mouth = World.HALF + World.CAR_HALF_L;
              Put(slow, mdir, 1, JM - mdir * (mouth + 24f), 5f);
              if (fast == "next lane") Put(quick, mdir, 0, JM - mdir * (mouth + 24f - off), 12.5f);
              else Put(quick, -mdir, 0, JM + mdir * (mouth + 24f - off), 12.5f);
              quick.vmax = 12.5f;
              s.route = new Route { axis = minor, road = side, dir = sdir, lane = 1 };
              s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
              var p = s.route.Point(J - sdir * (World.STOP_DIST + World.CAR_HALF_L + 1.5f)); s.PlaceEgo(p.x, p.y, s.route.Heading(), 0f);
              s.egoLineWait = 25f; s.traffic.egoArriveT = s.time - 25f;
              int c0 = s.crashes, cour0 = s.traffic.courtesies; bool went = false, frontOfSlow = false;
              for (int k = 0; k < 60 * 14; k++) {
                s.Step(1f / 60f);
                float d = (J - s.route.Along(s.ego.x, s.ego.z)) * sdir;
                if (cc != null && k % 15 == 0) Console.WriteLine($" t={s.time:0.00} ego d {d:0.0} v {s.ego.v:0.0} go {Signals.EgoGoI} held {s.traffic.WhyHeld} | slow s-JM {(slow.s - JM) * mdir:0.0} v {slow.v:0.0} court {slow.courtesyAt} lane {slow.lane} | quick s-JM {(quick.s - JM) * quick.dir:0.0} v {quick.v:0.0} lane {quick.lane} dir {quick.dir} crashes {s.crashes - c0}");
                if (!went && d < World.STOP_DIST + World.CAR_HALF_L - 1f) {
                  went = true;
                  frontOfSlow = slow.v < 0.5f && slow.courtesyAt >= 0;
                }
              }
              runs++; crashes += s.crashes - c0; if (went) out_++; if (s.traffic.courtesies > cour0) stopped++; if (frontOfSlow) inFront++;
              if (s.crashes > c0) Console.WriteLine($"   CRASH ({u.i},{u.j}) side dir {sdir} main dir {mdir} fast {fast} off {off}: {s.lastCrashWhat} at {s.lastCrashSpeed:0.0}");
            }
    Console.WriteLine($"courtesy test: {runs} runs, crashes {crashes}, slow car stopped for it {stopped}, ego out {out_} (in front of the stopped car {inFront})");
  }

  // The Unity city's solid things (buildings, walls, trees, parked cars), exported by the capture run: what the
  // cameras see here is what they see there. NOOBST=1: none (the old open city). TRUTH=1: decide on true positions.
  static List<Rect> city;
  static void City(Simulation s) {
    Simulation.DriveOnPerception = Environment.GetEnvironmentVariable("TRUTH") == null;
    if (Environment.GetEnvironmentVariable("NOOBST") != null) return;
    if (city == null) {
      city = new List<Rect>();
      foreach (var line in System.IO.File.ReadAllLines("D:/OctoCode/unity/Captures/obstacles.txt")) {
        var f = line.Split(' '); var inv = System.Globalization.CultureInfo.InvariantCulture;
        city.Add(new Rect(float.Parse(f[0], inv), float.Parse(f[1], inv), float.Parse(f[2], inv), float.Parse(f[3], inv)));
      }
    }
    s.obstacles.Clear(); s.obstacles.AddRange(city);
  }

  // Which solid things lie on the line from the cameras to (x, z)?
  static void Blockers(Simulation s, float x, float z) {
    float sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading), ax = s.ego.x + sn * 0.5f, az = s.ego.z + cs * 0.5f;
    Console.WriteLine($"      ray from ({ax:0.0},{az:0.0}) to ({x:0.0},{z:0.0}) dist {Mathf.Sqrt((x-ax)*(x-ax)+(z-az)*(z-az)):0.0} canSee {s.perception.CanSeePoint(s, x, z)}");
    foreach (var r in s.obstacles) {
      if (Mathf.Max(r.width, r.height) < 1.2f) continue;
      float t0 = 0f, t1 = 1f, dx = x - ax, dz = z - az; bool hit = true;
      foreach (var (p, q) in new[] { (-dx, ax - r.xMin), (dx, r.xMax - ax), (-dz, az - r.yMin), (dz, r.yMax - az) }) {
        if (Mathf.Abs(p) < 1e-6f) { if (q < 0f) { hit = false; break; } continue; }
        float t = q / p; if (p < 0f) { if (t > t1) { hit = false; break; } if (t > t0) t0 = t; } else { if (t < t0) { hit = false; break; } if (t < t1) t1 = t; }
      }
      if (hit && t0 < t1) Console.WriteLine($"      blocked by rect x {r.xMin:0.0}..{r.xMax:0.0} z {r.yMin:0.0}..{r.yMax:0.0}");
    }
  }

  // Two cars (or a car and the ego) overlapping within 16 m of the roundabout's middle, counted once a pair.
  static int RoundOverlaps(Simulation s, HashSet<long> seen) {
    var c = Round.Centre; int n0 = 0; var l = s.traffic.npcs;
    for (int i = 0; i < l.Count; i++) {
      var a = l[i]; if ((new Vector2(a.x, a.z) - c).sqrMagnitude > 16f * 16f) continue;
      if (World.Overlap(a.x, a.z, a.heading, a.halfL, a.halfW, s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L, World.CAR_HALF_W) && seen.Add(-1 - i)) { n0++; Console.WriteLine($"   ROUND OVERLAP t={s.time:0.0} ego with {a.axis} r{a.road} d{a.dir} turning {a.turning} turn {a.turn} goAt {a.goAt}"); }
      for (int j = i + 1; j < l.Count; j++) {
        var b = l[j]; if ((new Vector2(b.x, b.z) - c).sqrMagnitude > 16f * 16f) continue;
        if (a.still && b.still) continue;
        if (World.Overlap(a.x, a.z, a.heading, a.halfL, a.halfW, b.x, b.z, b.heading, b.halfL, b.halfW) && seen.Add((long)i * 100000 + j)) { n0++; Console.WriteLine($"   ROUND OVERLAP t={s.time:0.0} {a.axis} r{a.road} d{a.dir} l{a.lane} turning {a.turning} turn {a.turn} goAt {a.goAt} v {a.v:0.0} at ({a.x - c.x:0.0},{a.z - c.y:0.0}) with {b.axis} r{b.road} d{b.dir} l{b.lane} turning {b.turning} turn {b.turn} goAt {b.goAt} v {b.v:0.0} at ({b.x - c.x:0.0},{b.z - c.y:0.0})"); }
      }
    }
    return n0;
  }

  static void RNear(Simulation s) {
    var c = Round.Centre;
    Console.WriteLine($"     ego at ({s.ego.x - c.x:0.0},{s.ego.z - c.y:0.0}) v {s.ego.v:0.0} go {Signals.EgoGoI},{Signals.EgoGoJ}");
    foreach (var n in s.traffic.npcs) { float dx = n.x - c.x, dz = n.z - c.y; if (dx * dx + dz * dz > 48f * 48f) continue;
      Console.WriteLine($"     npc {n.axis} d{n.dir} l{n.lane} at ({dx:0.0},{dz:0.0}) v {n.v:0.0} kind {n.kind} still {n.still} turning {n.turning} u {n.u:0.00} turn {n.turn} for {n.plannedFor} goAt {n.goAt} lineWait {n.lineWait:0.0} mergeWait {n.mergeWait} standT {n.standT:0.0}"); }
    if (s.people != null) foreach (var w in s.people.all) { if (!w.active) continue; float dx = w.x - c.x, dz = w.z - c.y; if (dx * dx + dz * dz < 20f * 20f) Console.WriteLine($"     person ({dx:0.0},{dz:0.0}) on {w.OnCrossing} stopped {w.stopped}"); }
  }

  // The ego into the roundabout from each way in, each lane, taking each way out, with the day's traffic.
  static void RoundTest() {
    int runs = 0, through = 0, crashes = 0, touches = 0, rruns = 0, reds = 0, overlaps = 0; float waitSum = 0f, waitMax = 0f;
    string only = Environment.GetEnvironmentVariable("RCASE");
    foreach (Axis axis in new[] { Axis.NS, Axis.EW })
      foreach (int dir in new[] { 1, -1 })
        foreach (int turn in new[] { 1, 0, -1 })
          foreach (int lane in new[] { 1, 0 })
            for (uint seed = 1; seed <= 3; seed++) {
              if (only != null && only != $"{axis},{dir},{turn},{lane},{seed}") continue;
              var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
              s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
              if (Environment.GetEnvironmentVariable("NIGHT") != null || Environment.GetEnvironmentVariable("RAIN") != null) s.SetSight(Environment.GetEnvironmentVariable("NIGHT") != null, Environment.GetEnvironmentVariable("RAIN") != null);
              for (int w = 0; w < 60 * 30; w++) s.Step(1f / 60f); // the traffic settled in
              int road = axis == Axis.NS ? Round.I : Round.J, cross = Round.CrossOf(axis, road);
              float J = World.RoadPos(cross);
              s.route = new Route { axis = axis, road = road, dir = dir, lane = lane };
              s.ClearDestination(); s.autoDest = false; s.egoTurns = false; s.ClearDrive();
              foreach (var n in s.traffic.npcs) if (!n.still && n.axis == axis && n.road == road && n.dir == dir && Math.Abs(n.s - (J - dir * 55f)) < 12f) { n.s -= 30f * dir; n.Place(); }
              var p = s.route.Point(J - dir * 55f); s.PlaceEgo(p.x, p.y, s.route.Heading(), 5f);
              Autopilot.PlanTurn(s.plan, s.route, cross, turn);
              int c0 = s.crashes, t0 = s.touches, r0 = s.redRuns; float stood = 0f; bool past = false; var seen = new HashSet<long>(); int ov = 0; int rr0 = s.roundRuns;
              for (int k = 0; k < 60 * 90 && !past; k++) {
                s.Step(1f / 60f);
                ov += RoundOverlaps(s, seen);
                if (s.roundRuns != rr0) { rr0 = s.roundRuns; Console.WriteLine($"   ROUND RUN t={s.time:0.0}"); RNear(s); }
                float d = (J - s.route.Along(s.ego.x, s.ego.z)) * s.route.dir;
                if (s.ego.v < 0.3f && (s.route.axis == axis ? d > World.HALF && d < 80f : false)) stood += 1f / 60f;
                if (s.route.axis == axis && d < -(World.HALF + 8f)) past = true;
                if (s.route.axis != axis && s.turnsTaken > 0 && Math.Abs(s.route.Along(s.ego.x, s.ego.z) - World.RoadPos(road)) > World.HALF + 8f) past = true;
                if (only != null && k % 30 == 0) { var st = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z)); Console.WriteLine($" t={s.time:0.0} d {d:0.0} v {s.ego.v:0.0} lane {s.route.lane} chg {s.route.Changing} plan {s.plan.turn}/{s.plan.active} round {s.plan.round} stop {st.dist:0.0} {(st.cross >= 0 ? s.route.LightAt(st.cross, s.time).ToString() : "-")} go {Signals.EgoGoI},{Signals.EgoGoJ} cmd {s.lastCommand.accel:0.0}"); if (Environment.GetEnvironmentVariable("TNEAR") != null) Near(s);
                  if (Environment.GetEnvironmentVariable("RNEAR") is string rn && Math.Abs(s.time - float.Parse(rn)) < 0.26f) RNear(s); }
              }
              runs++; if (past) through++; crashes += s.crashes - c0; touches += s.touches - t0; rruns += s.roundRuns; reds += s.redRuns - r0; overlaps += ov;
              waitSum += stood; waitMax = Math.Max(waitMax, stood);
              if (!past || s.crashes > c0 || s.touches > t0 || s.roundRuns > 0 || s.redRuns > r0 || stood > 25f)
                Console.WriteLine($"   ROUND case {axis},{dir},{turn},{lane},{seed}: through {past}, crashes {s.crashes - c0} ({s.lastCrashWhat}), touches {s.touches - t0}, round runs {s.roundRuns}, red {s.redRuns - r0}, stood {stood:0.0} s, lane now {s.route.lane}, turns {s.turnsTaken}");
            }
    Console.WriteLine($"ROUND test: {runs} runs, {through} through, crashes {crashes}, touches {touches}, round runs {rruns}, red {reds}, overlaps in it {overlaps}, waited mean {waitSum / runs:0.0} s, max {waitMax:0.0} s");
  }

  static void ExamRun() { Console.OutputEncoding = System.Text.Encoding.UTF8;
    int forms = int.Parse(Environment.GetEnvironmentVariable("EXAM") ?? "1"); string only = Environment.GetEnvironmentVariable("ESTATION");
    Traffic.WithBuses = true; Walkers.WithAnimals = true;
    float sum = 0, taught = 0; int passed = 0;
    for (int form = 0; form < forms; form++) { if (Environment.GetEnvironmentVariable("EFORM") is string ef && int.Parse(ef) != form) continue;
      var exam = new Exam();
      for (int st = 0; st < Exam.STATIONS; st++) {
        if (only != null && int.Parse(only) != st + 1) continue;
        Simulation s = null; uint seed = Exam.Seed(st, form); int tries = 0;
        for (; tries < 40; tries++, seed++) {
          s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
          s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
          s.StartSomewhere(); s.modelStops = s.modelSigns = s.modelRound = Environment.GetEnvironmentVariable("EMODEL") == "planner";
          if (exam.Begin(s, st)) break;
        }
        if (tries == 40) { Console.WriteLine($"station {st + 1}: no city for it"); continue; }
        if (tries > 0 && Environment.GetEnvironmentVariable("EV") != null) Console.WriteLine($"   (station {st + 1}: seed +{tries})");
        int k = 0;
        // EMODEL: a stand-in model takes the exam (echo: the autopilot's own answers, five a second; nobrake: the
        // same but never braking; nopeople: the autopilot blind to people; straight: no model, the wheel straight and no pedal). EALONE: no safety driver.
        string em = Environment.GetEnvironmentVariable("EMODEL");
        if (em != null) { s.modelDrives = true; s.modelAlone = Environment.GetEnvironmentVariable("EALONE") != null; exam.results[st].driver = em; }
        bool wasTurn = false, wasTold = false;
        do {
          bool nowTurn = s.plan != null && s.plan.active, turnBegins = (nowTurn && !wasTurn || s.stopNow && !wasTold) && (em == "planner" || em == "echo") && NoTurnStart == null; wasTurn = nowTurn; wasTold = s.stopNow;
          // EDBG=1: once a second, what the planner model sees and answers against the autopilot.
          if (em == "planner" && k % int.Parse(Environment.GetEnvironmentVariable("EDBGN") ?? "60") == 0 && Environment.GetEnvironmentVariable("EDBG") != null) { var ff = new float[Scene.N]; Scene.Features(s, ff);
            Console.WriteLine($"   t={s.time:0.0} v {s.ego.v:0.0} expert a {s.expertCommand.accel:0.0} st {s.expertCommand.steer:0.00} model a {s.modelCommand.accel:0.0} st {s.modelCommand.steer:0.00} changing {s.route.Changing} | {string.Join(", ", Enumerable.Range(5, Scene.N - 5).Where(i => i != 6 && i != 27 && Math.Abs(ff[i] - Rest(i)) > 1e-3f).Select(i => $"{Scene.NAMES[i]} {ff[i]:0.00}"))}"); }
          if (em != null && (k % 12 == 0 || turnBegins)) { var x = s.expertCommand;
            s.modelCommand = em == "planner" ? (planner ??= LoadPlanner()).Drive(s) : em == "echo" ? x : em == "nobrake" ? new Command { steer = x.steer, accel = Mathf.Max(x.accel, 1f) } : em == "nopeople" ? Autopilot.Expert(s.ego, s.route, s.traffic.everything, s.time, null, s.plan) : default; s.modelStamp = s.time; }
          int hadFaults = exam.faults.Count;
          s.Step(1f / 60f); k++;
          // EFAULT=1: each fault as it is marked, with the time and what is round the car.
          if (exam.faults.Count > hadFaults && Environment.GetEnvironmentVariable("EFAULT") != null) { Console.WriteLine($" FAULT t={exam.Seconds:0.00} ego ({s.ego.x:0.0},{s.ego.z:0.0}) h{s.ego.heading:0.00} v {s.ego.v:0.0} lane {s.route.lane} {s.route.axis} r{s.route.road} d{s.route.dir} changing {s.route.Changing} plan {s.plan.turn}/{s.plan.active}: {exam.faults[exam.faults.Count - 1].what}"); Near(s); }
          if (only != null && k % (Environment.GetEnvironmentVariable("EFINE") != null ? 6 : 30) == 0) { var st2 = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z)); Console.WriteLine($" t={exam.Seconds:0.0} ego ({s.ego.x:0.0},{s.ego.z:0.0}) v {s.ego.v:0.0} acc {s.ego.accel:0.0} lane {s.route.lane} {s.route.axis} r{s.route.road} d{s.route.dir} turn {s.plan.turn} act {s.plan.active} stop {st2.dist:0.0} light {s.route.LightAt(st2.cross, s.time)} go {Signals.EgoGoI},{Signals.EgoGoJ} creep {Autopilot.SideCreep:0.0} wait {s.egoLineWait:0} pgo {s.plan.go} at {s.plan.at}");
            // ENEAR=<m>: with each of those lines, every vehicle within that many metres, in the car's own frame.
            if (Environment.GetEnvironmentVariable("ENEAR") is string enr) { float sn0 = Mathf.Sin(s.ego.heading), cs0 = Mathf.Cos(s.ego.heading), R0 = float.Parse(enr);
              foreach (var n in s.traffic.everything) { float ah = (n.x - s.ego.x) * sn0 + (n.z - s.ego.z) * cs0, lf = (n.x - s.ego.x) * cs0 - (n.z - s.ego.z) * sn0; if (ah * ah + lf * lf < R0 * R0) Console.WriteLine($"      near: ahead {ah:0.0} left {lf:0.0} v {n.v:0.0} {n.axis} r{n.road} d{n.dir} turning {n.turning} turn {n.turn} goAt {n.goAt} kind {n.kind}"); } }
            if (Environment.GetEnvironmentVariable("EDBG") != null) { string F(string n) { var f = typeof(Simulation).GetField(n, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance); return n + "=" + f?.GetValue(s); } Console.WriteLine($"      {F("laneHold")} {F("mergeAskT")} {F("backingUp")} {F("stuckFor")} {F("changeStall")} {F("angledStill")} changing {s.route.Changing} mergeLane {s.traffic.mergeLane} h {s.ego.heading:0.000} across {s.route.Across(s.ego.x, s.ego.z):0.00}");
              var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
              float sa = s.route.Along(s.ego.x, s.ego.z);
              var lf = typeof(Simulation).GetMethod("LaneFree", bf); var ld = typeof(Simulation).GetMethod("Lead", bf); var rb = typeof(Simulation).GetMethod("RoomBehind", bf); var ij = typeof(Simulation).GetMethod("InJunction", bf);
              object[] la = { sa, 0f }; var lead = ld.Invoke(s, la) as Npc;
              var sir = s.traffic.SirenBehind(s.route.axis, s.route.road, s.route.dir, sa, 110f, out var siren);
              Console.WriteLine($"      LaneFree(q) {lf.Invoke(s, new object[] { 1 - s.route.lane, sa, 7f, true })} LaneFree {lf.Invoke(s, new object[] { 1 - s.route.lane, sa, 7f, false })} lead {(lead == null ? "none" : lead.kind + " still " + lead.still)} gap {la[1]} room {rb?.Invoke(s, new object[] { sa })} inJ {ij?.Invoke(s, new object[] { sa })} {ij?.Invoke(s, new object[] { sa + s.route.dir * 7f })} siren {sir}"); }
            if (Environment.GetEnvironmentVariable("ENEAR") is string en && exam.Seconds >= float.Parse(en)) Near(s);
            if (Environment.GetEnvironmentVariable("EWALK") != null) foreach (var w in s.people.all) { float dx = w.x - s.ego.x, dz = w.z - s.ego.z; if (!w.active || dx*dx+dz*dz > 100f || World.Ground(w.x, w.z) > 0f) continue; float sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading); Console.WriteLine($"      walker fwd {dx*sn+dz*cs:0.0} side {dx*cs-dz*sn:0.0} state {w.state} bus {w.busStop} animal {w.animal} carWait {w.carWait:0.0} detour {w.detour:0.0}"); } }
        } while (!exam.Over);
      }
      exam.End();
      Console.Write(exam.Report($"{Environment.GetEnvironmentVariable("EMODEL") ?? "autopilot"}, form {form}"));
      sum += exam.Total; taught += exam.TotalTaught; if (exam.Passed) passed++;
    }
    if (Environment.GetEnvironmentVariable("EMODEL") != null) Console.WriteLine($"EXAM, stand-in model {Environment.GetEnvironmentVariable("EMODEL")}{(Environment.GetEnvironmentVariable("EALONE") != null ? ", alone" : ", with the safety driver")}: on the stations a model is taught {taught / forms:0.0} / 100");
    Console.WriteLine($"EXAM forms {forms}: passed {passed}, mean {sum / forms:0.0} (pass: all {Exam.STATIONS} stations finished, nothing that fails the exam, {Exam.PASS:0} of 100, none under {Exam.LEAST:0})");
  }
  // A scripted person at the keyboard takes exam stations: is what they do counted as it should be?
  //   kind: "careful" keeps the lane at 8 m/s and stops for red and DUR; "floor" never brakes; "straight" careful but never turns;
  //   "turn" careful and makes the turn it is told (at the roundabout: straight over the island, which fails).
  //   "ring" round the island as the traffic goes; "short" the short way to the left, against the ring.
  //   "obey" brakes hard 0.6 s after STOP is said; "late" after 2.5 s (careful does not hear it at all).
  //   "cutin" moves over into the inner lane right in front of a car coming up in it at 40 km/h.
  static void ManualTest() { Console.OutputEncoding = System.Text.Encoding.UTF8;
    Traffic.WithBuses = true; Walkers.WithAnimals = true;
    var cases = new (int st, string kind)[] { (0, "careful"), (0, "floor"), (3, "careful"), (3, "floor"), (9, "straight"), (10, "turn"), (9, "turn"), (2, "careful"), (1, "careful"), (4, "turn"), (4, "ring"), (4, "short"), (4, "straight"), (11, "careful"), (5, "careful"), (12, "careful"), (13, "careful"), (13, "floor"), (14, "careful"), (14, "obey"), (14, "late"), (14, "cutin") };
    // BADTEST=1: drivers who must not pass, each over the whole exam: one who never moves, one at 5 km/h, one who
    // never brakes, one at 60 everywhere, and one who keeps the lanes and the lights but sees no car and no person.
    bool bad = Environment.GetEnvironmentVariable("BADTEST") != null; var whole = new Dictionary<string, Exam>();
    if (bad) { var all = new List<(int, string)>(); foreach (var kd in new[] { "frozen", "crawl", "floor", "fast60", "blind" }) { whole[kd] = new Exam(); for (int st = 0; st < Exam.STATIONS; st++) all.Add((st, kd)); } cases = all.ToArray(); }
    foreach (var c in cases) {
      var exam = bad ? whole[c.kind] : new Exam(); Simulation s = null; uint seed = Exam.Seed(c.st, 0);
      for (int tries = 0; tries < 40; tries++, seed++) {
        s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
        s.StartSomewhere();
        if (exam.Begin(s, c.st)) break;
      }
      s.manual = true;
      var r0 = s.route; int turn = s.plan.turn, turnAt = s.plan.at; var next = s.plan.next; bool turning = false, turned = false; float stopped = 0f;
      List<Vector2> way = null; int wayI = 0; float saidFor = 0f;
      if (c.kind == "cutin") { var n = s.traffic.npcs.Find(q => q.kind == Npc.CAR && !q.still && !q.turning);
        n.axis = r0.axis; n.road = r0.road; n.dir = r0.dir; n.lane = 0; n.laneFrom = -1; n.laneT = 1f; n.turning = false; n.turn = 0; n.plannedFor = -1; n.goAt = -1; n.mergeWait = false;
        n.s = r0.Along(s.ego.x, s.ego.z) - r0.dir * 16f; n.v = 11f; n.Place(); }
      if (c.kind == "ring" || bad && c.st == 4) { way = new List<Vector2>(); Round.Path(r0.axis, r0.dir, turn, way); }
      // (From the south, to leave by the east going +x: the short way is under the middle, against the ring.)
      if (c.kind == "short") { way = new List<Vector2>(); var mid = Round.Centre; var pts = new[] { (-5.25f, -13.8f), (-5.25f, -9f), (-2f, -7f), (3f, -4.5f), (7f, 0f), (10f, 5.25f), (24f, 5.25f) };
        for (int q = 0; q + 1 < pts.Length; q++) for (int u = 0; u < 8; u++) way.Add(mid + Vector2.Lerp(new Vector2(pts[q].Item1, pts[q].Item2), new Vector2(pts[q + 1].Item1, pts[q + 1].Item2), u / 8f)); }
      int k = 0;
      do {
        var e = s.ego; var r = s.route;
        float steer, accel;
        float C(Route q) => (q.axis == Axis.NS ? -1f : 1f) * q.dir * World.LANE_OFFSETS[q.lane] + World.RoadPos(q.road);
        float Keep(Route q, float centre) {
          float leftErr = (q.Across(e.x, e.z) - centre) * (q.axis == Axis.NS ? q.dir : -q.dir);
          float hErr = Mathf.DeltaAngle(e.heading * Mathf.Rad2Deg, q.Heading() * Mathf.Rad2Deg) * Mathf.Deg2Rad;
          return Mathf.Clamp(0.9f * hErr - 0.12f * leftErr, -0.5f, 0.5f);
        }
        float want = c.kind == "crawl" ? 1.39f : c.kind == "fast60" ? 16.7f : c.kind == "frozen" ? 0f : 8f;
        float along = r0.Along(e.x, e.z);
        if ((c.kind == "turn" || bad) && turn != 0 && !turned) {
          float toEdge = (World.RoadPos(turnAt) - along) * r0.dir - World.HALF - World.CAR_HALF_L;
          if (toEdge < 25f) want = Mathf.Min(want, 3.5f);
          if (toEdge < (turn > 0 ? 1.5f : -4.5f)) turning = true;
        }
        if (way != null && !turned && (turning || (World.RoadPos(turnAt) - along) * r0.dir < World.STOP_DIST + 0.5f)) {
          // Along the given way: steer at the point 3.5 m further on it than where the car is.
          turning = true; var at = new Vector2(e.x, e.z);
          while (wayI + 1 < way.Count && (way[wayI + 1] - at).sqrMagnitude <= (way[wayI] - at).sqrMagnitude) wayI++;
          int aim = wayI; float run = 0f; while (aim + 1 < way.Count && run < 3.5f) { run += (way[aim + 1] - way[aim]).magnitude; aim++; }
          float hErr = Mathf.DeltaAngle(e.heading * Mathf.Rad2Deg, Mathf.Atan2(way[aim].x - e.x, way[aim].y - e.z) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
          steer = Mathf.Clamp(1.6f * hErr, -0.55f, 0.55f); want = Mathf.Min(want, 4f);
          if (wayI >= way.Count - 3) turned = true;
        }
        else if (way != null && !turned) steer = Keep(r0, C(r0));
        else if (turning && !turned) {
          float hErr = Mathf.DeltaAngle(e.heading * Mathf.Rad2Deg, next.Heading() * Mathf.Rad2Deg) * Mathf.Deg2Rad;
          steer = Mathf.Clamp(1.6f * hErr, -0.55f, 0.55f); want = Mathf.Min(want, 3f);
          if (Mathf.Abs(hErr) < 0.25f) turned = true;
        }
        else if (turned) steer = Keep(next, C(next));
        else if (c.kind == "cutin") steer = Keep(r0, C(r0) + (World.LANE_OFFSETS[0] - World.LANE_OFFSETS[1]) * (r0.axis == Axis.NS ? -1f : 1f) * r0.dir);
        else steer = Keep(r0, C(r0));
        accel = Mathf.Clamp(1.5f * (want - e.v), -3f, 2.2f);
        if (c.kind != "floor" && !turning) {
          var q = turned ? next : r0;
          var st = q.NextStop(q.Along(e.x, e.z), -1f);
          bool side = st.cross >= 0 && Signals.SideRoad(q.axis, q.road, st.cross, out _);
          bool red = st.cross >= 0 && !side && q.LightAt(st.cross, s.time) != OctoDrive.Light.Green;
          bool hold = red || side && stopped < 1.5f;
          if (hold && st.dist < 60f) { float room = st.dist - World.CAR_HALF_L - 1f; accel = Mathf.Min(accel, room < 0.3f ? -4f : -e.v * e.v / (2f * room) + (e.v < 2f && room > 1f ? 1f : 0f)); }
          if (side && st.dist - World.CAR_HALF_L < 2.5f && e.v < 0.2f) stopped += 1f / 60f;
          if (st.cross < 0 || st.dist > 20f) stopped = 0f;
        }
        if (c.kind == "floor") accel = 2.2f;
        if (c.kind == "obey" || c.kind == "late") { saidFor = exam.say == "STOP!" ? saidFor + 1f / 60f : 0f; if (saidFor > (c.kind == "obey" ? 0.6f : 2.5f)) accel = e.v > 0.1f ? -8f : 0f; }
        if (c.kind == "frozen") accel = e.v > 0.1f ? -6f : 0f;
        s.manualCommand = new Command { steer = steer, accel = accel };
        s.Step(1f / 60f); k++;
        if (Environment.GetEnvironmentVariable("MNEAR") is string mn && int.Parse(mn) == Array.IndexOf(cases, c) && k % 15 == 0) { Console.WriteLine($" t={exam.Seconds:0.00} ego ({e.x:0.0},{e.z:0.0}) v{e.v:0.0}"); Near(s); }
        if (Environment.GetEnvironmentVariable("MTRACE") is string mt && int.Parse(mt) == Array.IndexOf(cases, c) && k % 30 == 0) Console.WriteLine($" t={exam.Seconds:0.0} ego ({e.x:0.0},{e.z:0.0}) h{e.heading:0.00} v{e.v:0.0} steer {steer:0.00} acc {accel:0.0} route {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} turning {turning} turned {turned}");
      } while (!exam.Over && k < 60 * 200);
      exam.Stop();
      var res = exam.results[c.st];
      if (bad) { if (c.st == Exam.STATIONS - 1) { Console.Write(exam.Report("bad driver: " + c.kind)); Console.WriteLine($"BAD {c.kind}: {exam.Total:0} / 100, {exam.Verdict}{(exam.Passed ? "   <-- PASSED: THE MARKING IS WRONG" : "")}"); } continue; }
      Console.WriteLine($"MANUAL station {c.st + 1} ({Exam.Names[c.st]}), {c.kind}: {res.points:0.#}/10 in {res.seconds:0} s{(res.grave ? " FAILED" : res.finished ? "" : " not finished")}");
      foreach (var f in exam.faults) Console.WriteLine($"     {(f.grave ? "fails" : "-" + f.points.ToString("0.#"))}: {f.what}");
    }
  }
  // Stand-in "models" at the wheel, to see what the safety driver makes of them: the autopilot's own answer
  // (echo), the same but never braking (nobrake), the same but never setting off (frozen), and none at all (straight).
  static void GuardTest() { Console.OutputEncoding = System.Text.Encoding.UTF8;
    Traffic.WithBuses = true; Walkers.WithAnimals = true;
    foreach (string kind in new[] { "echo", "nobrake", "frozen", "straight" }) {
      float km = 0, time = 0, guard = 0, own = 0; int takes = 0, crashes = 0; var why = new SortedDictionary<string, int>();
      foreach (uint seed in new uint[] { 301, 302, 303, 304 }) {
        var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
        s.StartSomewhere(); s.autoDest = true;
        for (int k = 0; k < 300; k++) s.Step(1f / 60f);
        s.modelDrives = true; int seen = 0, c0 = s.crashes;
        bool wasTurn = false;
        for (int k = 0; k < 60 * 180; k++) {
          var e = s.expertCommand;
          // (The autopilot's echo answers at once when its turn begins, as the planner model does: PLATE=1, not.)
          bool nowTurn = s.plan != null && s.plan.active, turnBegins = nowTurn && !wasTurn && kind == "echo" && NoTurnStart == null; wasTurn = nowTurn;
          if (k % 12 == 0 || turnBegins) { // five looks a second, as the model has
            s.modelCommand = kind == "echo" ? e : kind == "nobrake" ? new Command { steer = e.steer, accel = Mathf.Max(e.accel, 1f) }
                           : kind == "frozen" ? new Command { steer = e.steer, accel = Mathf.Min(e.accel, 0f) } : default;
            s.modelStamp = s.time; }
          int cb = s.crashes; float vb = s.ego.v; var eb = s.expertCommand; var mb = s.modelCommand; float gb = s.guardT; string wb = s.guardWhy;
          s.Step(1f / 60f);
          if (s.crashes > cb && Environment.GetEnvironmentVariable("GDBG") == kind) Console.WriteLine($"   CRASH {seed} t={s.time:0.0} into {s.lastCrashWhat} at {s.lastCrashSpeed:0.0} m/s; before: v {vb:0.0} guardT {gb:0.0} ({wb}) expert a {eb.accel:0.0} st {eb.steer:0.00} model a {mb.accel:0.0}; active {s.plan.active} changing {s.route.Changing}");
          if (Environment.GetEnvironmentVariable("GTRACE") is string gt && kind == "straight" && seed == 302 && s.time > float.Parse(gt) && s.time < float.Parse(gt) + 6f && k % 12 == 0) Console.WriteLine($"   t={s.time:0.0} ego ({s.ego.x:0.0},{s.ego.z:0.0}) h{s.ego.heading:0.00} v{s.ego.v:0.0} route {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} chg {s.route.Changing} plan at {s.plan.at} turn {s.plan.turn} act {s.plan.active} guardT {s.guardT:0.0} {s.guardWhy} exp a {s.expertCommand.accel:0.0} st {s.expertCommand.steer:0.00} last st {s.lastCommand.steer:0.00} a {s.lastCommand.accel:0.0} manual {s.manual} has {s.ModelHasIt}");
          if (s.takeovers > seen) { seen = s.takeovers; why[s.guardWhy] = why.TryGetValue(s.guardWhy, out int c) ? c + 1 : 1;  if (Environment.GetEnvironmentVariable("GDBG") == kind) Console.WriteLine($"   {seed} t={s.time:0.0} {s.guardWhy}: v {s.ego.v:0.0} active {s.plan.active} turn {s.plan.turn} round {s.plan.round} changing {s.route.Changing} off lane {Mathf.Abs(s.route.Across(s.ego.x, s.ego.z) - s.route.CentreAt(s.route.Along(s.ego.x, s.ego.z))):0.00} off turn {(s.plan.active ? Autopilot.OffTurn(s.plan, s.ego.x, s.ego.z) : 0f):0.00} model a {s.modelCommand.accel:0.0} st {s.modelCommand.steer:0.00} expert a {s.expertCommand.accel:0.0} st {s.expertCommand.steer:0.00} rev {s.expertCommand.reverse}"); }
        }
        km += s.modelKm; time += s.modelTime; guard += s.guardTime; own += s.ownTime; takes += s.takeovers; crashes += s.crashes - c0;
      }
      Console.WriteLine($"GUARD {kind,-8}: {km:0.00} km by it, {takes} takeovers = {(takes > 0 ? km * 1000 / takes : km * 1000):0} m a takeover, at the wheel {100 * time / Mathf.Max(1, time + guard):0}%, the autopilot's own parts {own:0} s of {time + guard + own:0}, crashes {crashes}; {string.Join(", ", why.Select(p => p.Key + " " + p.Value))}");
    }
  }
  static PlannerNet planner;
  static PlannerNet LoadPlanner() {
    string file = Environment.GetEnvironmentVariable("PNET") ?? "../../train/planner/planner.bytes";
    return PlannerNet.Load(System.IO.File.ReadAllBytes(file)) ?? throw new Exception($"no planner model in {file}");
  }
  // The planner model (the one that drives from numbers, Planner.cs), taught and tried without Unity.
  //   PLAN=record POUT=<file> ./h.exe <minutes> <seeds>   the autopilot drives; five times a second what the car
  //                                                         observes and what the autopilot did go to the file
  //   PLAN=drive [POUT=<file>] [PNET=<weights>] ./h.exe <minutes> <seeds>
  //                                                         the model drives with the autopilot as safety driver;
  //                                                         metres per takeover; with POUT what it saw and what the
  //                                                         autopilot would have done go to the file (to learn from)
  // Odd seeds take turns as they come, even ones drive to places; every fourth is at night in rain.
  /// PLATE=1: the model is not asked again when its turn begins (to measure what that is worth).
  static readonly string NoTurnStart = Environment.GetEnvironmentVariable("PLATE");
  /// What an input reads with nothing there (so a printout can leave it out).
  static float Rest(int i) => i == 10 ? 1.5f : i == 13 || i == 14 || i == 15 || i == 20 || i == 23 ? 2f : i == 33 ? 2f : i == 24 ? 1f : 0f;
  /// A driver with no network: the same inputs and rules of thumb written by hand in an hour, each from an input's
  /// name (what the inputs are worth without learning). Pedal: towards the speed allowed (4 m/s in a right turn, 6 in
  /// a left, the pace an input gives before a turn, the roundabout or in a short swing), no closer to the car ahead
  /// than the IDM gap, and the hardest stop an input asks for where its condition holds (the line when the junction
  /// is busy or full, the turn's start when someone oncoming is under 4 s away); standing where an input says it is
  /// at its mark. Wheel: at the point of its way 7 m on (5 m in a turn). PLAN=formula0 is the first, naive one.
  static Command Formula(float[] f, bool naive = false) {
    float v = f[5] * 10f, allowed = Mathf.Max(0.5f, f[6] * 15f);
    float Pace(float want) => Mathf.Clamp(2.2f * (1f - Mathf.Pow(v / Mathf.Max(0.5f, want), 4f)), -3.5f, 2.2f);
    float a = Mathf.Min(Mathf.Clamp(0.8f * (allowed - v), -2f, 2.2f), 2.2f * (1f - Mathf.Pow(v / allowed, 4f) - 2f * f[37]));
    float need = 0f; foreach (int i in new[] { 36, 38, 39, 41, 42, 51, 55, 58, 69 }) need = Mathf.Max(need, f[i] * 6f);
    if (naive || f[73] < 0.5f) need = Mathf.Max(need, f[40] * 6f); // (on yellow: not when it is too late to stop)
    bool stand = false; foreach (int i in new[] { 46, 47, 48, 49, 50, 54, 56, 70 }) stand |= f[i] > 0.5f;
    if (f[72] > 0.5f) need = 6f;
    if (naive) { if (f[43] > 0f || f[44] > 0f) a = Mathf.Min(a, -1.5f); }
    else {
      bool turning = f[7] > 0.5f;
      if (turning) a = Mathf.Min(a, Pace(f[8] > 0f ? 4f : 6f));
      else if (f[8] != 0f && f[9] < 1.55f) a = Mathf.Min(a, Pace(v - 5f * f[43]));
      if (f[23] < 1f && !turning) a = Mathf.Min(a, Pace(v - 5f * f[44]));
      if (f[57] > 0f) a = Mathf.Min(a, Pace(v - 5f * (f[57] - 1f)));
      if (f[21] > 0.5f || f[22] > 0.5f) { need = Mathf.Max(need, f[45] * 6f); stand |= f[15] * 45f < 3f; }
      if (f[8] < 0f && !turning && (f[24] * 8f < 4f || f[61] > 0.5f) || f[25] > 0.5f) { need = Mathf.Max(need, f[52] * 6f); stand |= f[53] > 0.5f; }
      if (f[59] > 0.5f) stand = true;
    }
    if (need >= 1.2f) a = Mathf.Min(a, -Mathf.Min(need, 6f));
    if (stand) a = Mathf.Min(a, -2f);
    if (f[63] > 0.5f) a = Mathf.Min(a, -3f);
    if (f[71] > 0.5f) a = Mathf.Min(a, v > 0.2f ? -4f : -1f);
    if (f[64] > 0.5f) a = Mathf.Min(a, f[66] > 0.5f ? -3f : f[65] * 3f);
    if (f[62] > 0.5f) a = -7.5f;
    float bend = f[7] > 0.5f ? f[0] : f[1], reach = f[7] > 0.5f ? 5f : 7f;
    return new Command { steer = Mathf.Clamp(Mathf.Atan(2f * 2.9f * Mathf.Sin(bend) / reach), -0.5f, 0.5f), accel = Mathf.Clamp(a, -9f, 2.5f) };
  }
  static void PlanRun(string mode, int minutes, uint[] seeds) {
    Traffic.WithBuses = true; Walkers.WithAnimals = true;
    // PLAN=record: the autopilot drives. drive: the model does. echo: the autopilot's own answers stand in for a
    // model (what this measure gives a perfect pupil). none: no model at all, the wheel straight and no pedal.
    bool drive = mode != "record"; var net = mode == "drive" ? LoadPlanner() : null;
    // formula: no network, a rule of thumb written by hand over the same inputs (what the inputs alone are worth).
    Command Answer(Simulation s, float[] f) => net != null ? net.Run(f) : mode == "echo" ? s.expertCommand : mode == "formula" ? Formula(f) : mode == "formula0" ? Formula(f, true) : default;
    // PFIRST=1: each drive ends at its first serious fault (a crash, a red light, a person touched, pulling out in
    // front of a car, a DUR sign run, 20 s standing with the way clear; and, as in the exam: not giving way at the
    // roundabout, holding an ambulance up, passing half a metre from someone in the road, 15 km/h over the limit
    // for a second, a second on the wrong side of the road, not stopping within 8 s of being told to): how far
    // it got, and what the fault was. With PLAN=record and no POUT it is the autopilot itself that is measured,
    // answering every step (the model and `echo` answer five times a second).
    bool first = Environment.GetEnvironmentVariable("PFIRST") != null; var firsts = new List<float>();
    string outFile = Environment.GetEnvironmentVariable("POUT");
    using var bw = outFile != null ? new System.IO.BinaryWriter(System.IO.File.Open(outFile, System.IO.FileMode.Append)) : null;
    var f = new float[Scene.N]; long rows = 0; int shown = 0, hards = 0, overs = 0, kicks = 0, aimed = 0, stalls = 0, shorts = 0, rushes = 0, holds = 0; var turns = new int[2, 5]; var turnNear = new[] { 99f, 99f }; var turnTop = new float[2]; var lates = new[] { new List<float>(), new List<float>() }; var parts = new SortedDictionary<string, int>();
    var tally = Environment.GetEnvironmentVariable("PWHY") != null ? new SortedDictionary<string, int>() : null;
    float km = 0, time = 0, guard = 0, own = 0; int takes = 0, crashes = 0, noAns = 0; var why = new SortedDictionary<string, int>();
    foreach (uint seed in seeds) {
      var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
      s.StartSomewhere(); s.SetSight(seed % 4 == 3, seed % 4 == 3);
      s.autoDest = seed % 2 == 0; if (!s.autoDest) s.ClearDestination();
      for (int k = 0; k < 300; k++) s.Step(1f / 60f);
      s.modelDrives = drive; int seen = 0, crashSeen = s.crashes, c0 = s.crashes, red0 = s.redRuns, dur0 = s.durRuns, pri0 = s.priorityRuns, tch0 = s.touches, rr0 = s.roundRuns, ev0 = s.evNoYield; float idle = 0f, odo = 0f, overT = 0f, wrongT = 0f, toldFor = 0f; bool faulted = false;
      // PALONE=1: no safety driver at all, not even where a model is not taught yet (sirens, DUR, YOL VER, the roundabout).
      s.modelAlone = drive && Environment.GetEnvironmentVariable("PALONE") != null;
      // PEVERY: steps between the model's answers (12 = five a second, as the camera model; this one is cheap
      // enough to answer every step). Rows are written five times a second either way.
      // And at once when its turn begins (PLATE=1: not).
      int every = int.Parse(Environment.GetEnvironmentVariable("PEVERY") ?? "12"); bool wasTurn = false, wasTold = false;
      // Told to stop now and then, as in the exam: at speed, about once a minute; let go two seconds after it stands.
      s.modelStops = s.modelSigns = s.modelRound = true; float tellAt = 20f + seed % 40, stoodFor = 0f;
      Npc hardLead = null; float hardAt = 35f + seed % 30, hardV = 0f, hardStood = 0f, kickAt = 10f + seed % 10, aimAt = 15f + seed % 7, stallAt = 12f + seed % 9, shortAt = 20f + seed % 11; int heldTurn = 0; float holdFrom = 6f, lateT = 0f; bool manSeen = false; int overAt = -1, reds = 0; bool rushed = false, met = false; int soloTouch = 0; float soloGap = 99f, met0 = 0f, near0 = 99f, top0 = 0f;
      for (int k = 0; k < 60 * 60 * minutes; k++) {
        float clock = k / 60f;
        // (On an open stretch only, as in the exam: told to stop in a junction it stood there through the light's change.)
        if (!s.stopNow && clock >= tellAt && s.ego.v > 5f && s.ExpertOnly() == null && !s.plan.active) {
          float at = s.route.Along(s.ego.x, s.ego.z), to = at + s.route.dir * 40f, from = at - s.route.dir * 8f;
          if (Traffic.OpenRoad(s.route.axis, s.route.road, Mathf.Min(from, to), Mathf.Max(from, to))) s.stopNow = true;
        }
        // Two things that happen too seldom to be learnt from watching, put into the drives that are recorded for
        // teaching (not into the test drives): the car ahead braking as hard as it can (the exam's station 13),
        // and the car standing with its nose over a red light's line (three rows in 144,000 otherwise).
        if (bw != null && !first) {
          float along = s.route.Along(s.ego.x, s.ego.z);
          if (hardLead == null && clock >= hardAt && s.ego.v > 4f && !s.stopNow && !s.plan.active && !s.route.Changing && s.ExpertOnly() == null) {
            foreach (var n in s.traffic.npcs) {
              float gap = (n.s - along) * s.route.dir;
              if (n.kind != Npc.CAR || n.still || n.turning || n.axis != s.route.axis || n.road != s.route.road || n.dir != s.route.dir || n.lane != s.route.lane || n.laneT < 1f || gap < 8f || gap > 35f || n.v < 3f) continue;
              if (!Traffic.OpenRoad(n.axis, n.road, Mathf.Min(n.s - 5f, n.s + n.dir * 22f), Mathf.Max(n.s + 5f, n.s + n.dir * 22f))) continue;
              hardLead = n; hardV = n.v; hardStood = 0f; hards++; break;
            }
          }
          if (hardLead != null) {
            hardV = Mathf.Max(0f, hardV - 7f / 60f); hardLead.v = hardV; hardLead.braking = true;
            if (hardV <= 0f) hardStood += 1f / 60f;
            if (hardStood > 2f || hardLead.turning) { hardLead = null; hardAt = clock + 30f + (seed * 13 + k) % 30; }
          }
          // And a push off its way now and then (the heading knocked 3 to 6 degrees aside): a model that only ever
          // saw the autopilot in the middle of its lane has never seen how it comes back to it, nor what it does
          // when its nose points at something beside the lane.
          if (s.ego.v > 3f && !s.plan.active && !s.stopNow && hardLead == null && s.ExpertOnly() == null && (clock >= kickAt || clock >= aimAt)) {
            uint h = (uint)(seed * 2654435761u + (uint)k * 40503u); h ^= h >> 13; h *= 2246822519u; h ^= h >> 16;
            // Some of them towards something standing beside its way (a parked van, a queue in the next lane), and
            // harder: that is where the car's own sweep, not its lane, is what it must brake for.
            float sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading), side = 0f;
            if (clock >= aimAt) foreach (var n in s.traffic.everything) {
              float ah = (n.x - s.ego.x) * sn + (n.z - s.ego.z) * cs, lf = (n.x - s.ego.x) * cs - (n.z - s.ego.z) * sn;
              // (Measured to its near end, not its middle: the roadworks are long, and the car was once turned into them
              // with a metre to go, which no driver could have stopped in.)
              if (n.v < 0.5f && ah - n.halfL > 2.7f + 1.2f * s.ego.v && ah - n.halfL < 5.7f + 2.5f * s.ego.v && Mathf.Abs(lf) > 1.6f && Mathf.Abs(lf) < 4.5f) { side = Mathf.Sign(lf); break; }
            }
            // No push that leaves the car's body, as it is then pointing, meeting something before it could stop
            // (braking 6 m/s2, and 1.5 m more): a push of 5 degrees with a parked van's tail 2.4 m ahead and just
            // clear of its corner put the corner into the van, which no driver could have stopped.
            bool Stoppable(float turn) {
              float hh = s.ego.heading + turn, far = s.ego.v * s.ego.v / 12f + 1.5f;
              foreach (var n in s.traffic.everything) {
                if ((n.x - s.ego.x) * (n.x - s.ego.x) + (n.z - s.ego.z) * (n.z - s.ego.z) > (far + 12f) * (far + 12f)) continue;
                for (float d = 0f; d <= far; d += 0.5f)
                  if (World.Overlap(s.ego.x + Mathf.Sin(hh) * d, s.ego.z + Mathf.Cos(hh) * d, hh, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.15f, n.x, n.z, n.heading, n.halfL, n.halfW)) return false;
              }
              return true;
            }
            float aimBy = side * (0.12f + 0.06f * ((h >> 8) % 100) / 100f), kickBy = ((h & 1) == 0 ? 1f : -1f) * (0.05f + 0.05f * ((h >> 8) % 100) / 100f);
            if (side != 0f && Stoppable(aimBy)) { s.ego.heading += aimBy; aimed++; kicks++; aimAt = clock + 14f + (h >> 16) % 12; kickAt = Mathf.Max(kickAt, clock + 6f); }
            else if (clock >= kickAt && Stoppable(kickBy)) { s.ego.heading += kickBy; kicks++; kickAt = clock + 12f + (h >> 16) % 14; }
          }
          // And the car finding itself standing (its speed taken away) where nothing calls for it, most of all with
          // someone on the pavement near by: pulling away is then seen in every kind of place, not only at lines
          // and behind queues. A model that had only seen the car stand where it had to took standing, with a
          // person near, for a reason to stay: it stood at a crossing after the person had gone, 20 s and more.
          bool manNear = f[14] > 0f && f[14] < 0.5f;
          if (clock >= (manNear ? stallAt - 8f : stallAt) && s.ego.v > 2f && !s.plan.active && !s.stopNow && hardLead == null && s.ExpertOnly() == null && s.expertCommand.accel > -0.3f) {
            s.ego.v = 0f; stalls++; stallAt = clock + 16f + (seed * 31 + k) % 12;
          }
          // And stopped short: its speed taken away while it is braking to a stop, so that it stands some metres
          // before the place it was stopping at (a line, a turn's start, a queue's tail). The autopilot always
          // stops on its mark, so "standing short of it" was in no drive; a model that stopped 1.4 m short of a
          // left turn's start stood there with the way clear, 20 s and more (the turn begins only from its start).
          else if (clock >= shortAt && s.ego.v > 1.5f && s.ego.v < 6f && !s.plan.active && !s.stopNow && hardLead == null && s.ExpertOnly() == null && s.expertCommand.accel < -1f && s.expertCommand.accel > -4f) {
            s.ego.v = 0f; shorts++; shortAt = clock + 14f + (seed * 17 + k) % 12;
          }
          // And too fast in a turn, every turn where it can be (1 to 2.5 m/s more, all at once, with nothing close ahead): the
          // autopilot enters at the turn's pace, so what it does when over it was in a dozen rows of the right turns.
          // Or standing in it (held there for a second) with someone on the crossing it ends over and room to go on: of the
          // rows that show that, all but 200 in half a million said wait, and the models stood there too.
          if (heldTurn > 0) { heldTurn--; if (s.plan.active && !s.stopNow) s.ego.v = 0f; else heldTurn = 0; }
          // (At a different distance from it each time, 2 to 10 m: always at the turn's start, a model learns that one place.)
          else if (s.plan.active && !rushed && k % 12 == 1 && f[26] > 0f && !s.stopNow && s.ExpertOnly() == null
                   && Autopilot.ToExitCrossing(s.plan, s.ego.x, s.ego.z) is float toMan && toMan > 1.5f && toMan < holdFrom)
            { rushed = true; heldTurn = 36 + (int)((seed * 13 + (uint)k) % 36); holds++; }
          if (!s.plan.active) { rushed = false; uint hh = (uint)(seed * 2246822519u + (uint)(k / 60) * 2654435761u); hh ^= hh >> 15; hh *= 3266489917u; hh ^= hh >> 16; holdFrom = 2f + 8f * (hh % 1000) / 1000f; }
          else if (!rushed && k % 12 == 1 && s.ego.v > 2.5f && (f[26] == 0f || (int)(holdFrom * 100f) % 3 == 0) && !s.stopNow && s.ExpertOnly() == null) {
            rushed = true; uint h = (uint)(seed * 2654435761u + (uint)k * 40503u); h ^= h >> 13; h *= 2246822519u; h ^= h >> 16;
            float to = Mathf.Min(8.5f, s.ego.v + 1f + 1.5f * (h % 100) / 100f), more = to * to / (s.ego.v * s.ego.v);
            bool clear = f[10] > 0.4f && f[13] > 0.5f && f[14] > 0.3f; for (int i = 69; i <= 72; i++) clear &= f[i] < 0.01f;
            if (clear && f[51] * more < 0.8f && f[38] * more < 0.5f) { s.ego.v = to; rushes++; }
          }
          var line = s.route.NextStop(along);
          if (s.ego.v < 0.05f && !s.stopNow && !s.plan.active && line.cross >= 0 && line.dist > 1.2f && line.dist < 1.9f && line.cross != overAt
              && !(s.plan.turn != 0 && s.plan.at == line.cross) && s.route.LightAt(line.cross, s.time) == OctoDrive.Light.Red
              && !Signals.SideRoad(s.route.axis, s.route.road, line.cross, out _) && !Round.On(s.route.axis, s.route.road, line.cross)) {
            overAt = line.cross;
            if (++reds % 3 == 0) { float on = line.dist + 0.4f + 0.1f * (reds / 3 % 8); s.ego.x += Mathf.Sin(s.ego.heading) * on; s.ego.z += Mathf.Cos(s.ego.heading) * on; overs++; }
          }
          if (line.cross != overAt && line.dist > 5f) overAt = -1;
        }
        if (s.stopNow) { stoodFor = s.ego.v < 0.2f ? stoodFor + 1f / 60f : 0f; if (stoodFor > 2f) { s.stopNow = false; stoodFor = 0f; tellAt = clock + 45f + (seed * 7 + k) % 40; } }
        bool nowTurn = s.plan != null && s.plan.active, turnBegins = (nowTurn && !wasTurn || s.stopNow && !wasTold) && NoTurnStart == null; wasTurn = nowTurn; wasTold = s.stopNow;
        if (drive && (k % every == 0 || turnBegins) && k % 12 != 0) { Scene.Features(s, f); s.modelCommand = Answer(s, f); s.modelStamp = s.time; }
        if (k % 12 == 0) {
          Scene.Features(s, f);
          var e = s.expertCommand;
          if (drive) { s.modelCommand = Answer(s, f); s.modelStamp = s.time; }
          if (Environment.GetEnvironmentVariable("PTRACE") is string pt && s.time > float.Parse(pt) - 5f && s.time < float.Parse(pt) + 0.6f) {
            // Which car is the autopilot braking for? The one without which it would not.
            float with = Autopilot.Expert(s.ego, s.route, s.traffic.everything, s.time, s.people, s.plan).accel, sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading);
            // PNEAR=<m>: where the car is and what it plans, then every vehicle within that many metres, in the car's own frame
            // (and on the map).
            if (Environment.GetEnvironmentVariable("PNEAR") != null) Console.WriteLine($"      ego ({s.ego.x:0.0},{s.ego.z:0.0}) h {s.ego.heading * Mathf.Rad2Deg:0} {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} plan turn {s.plan.turn} at {s.plan.at} active {s.plan.active} go {s.plan.go} round {s.plan.round} waited {s.plan.waited:0.0}");
            if (Environment.GetEnvironmentVariable("PNEAR") != null) Console.WriteLine($"      let go at a side road: {(Signals.EgoGoI >= 0 ? Signals.EgoGoI + "," + Signals.EgoGoJ : "no")}; main road hidden at: {string.Join(" ", s.traffic.egoUnseen.Select(q => $"({q.x:0},{q.z:0}) d{q.dir}"))}; held by: {s.traffic.WhyHeld}");
            if (Environment.GetEnvironmentVariable("PNEAR") is string pn) foreach (var n in s.traffic.everything) {
              float ah = (n.x - s.ego.x) * sn + (n.z - s.ego.z) * cs, lf = (n.x - s.ego.x) * cs - (n.z - s.ego.z) * sn;
              if (ah * ah + lf * lf < float.Parse(pn) * float.Parse(pn)) Console.WriteLine($"      near: {(Autopilot.View != null && Autopilot.View(n) == null ? "NOT SEEN " : "")}kind {n.kind} ahead {ah:0.0} left {-lf:0.0} v {n.v:0.0} heading off {Mathf.DeltaAngle(s.ego.heading * Mathf.Rad2Deg, n.heading * Mathf.Rad2Deg):0} still {n.still} turning {n.turning} lane {n.lane} laneT {n.laneT:0.00} from {n.laneFrom} turn {n.turn} for {n.plannedFor} goAt {n.goAt} at ({n.x:0.0},{n.z:0.0}) {n.axis} r{n.road} d{n.dir}");
            }
            foreach (var n in s.traffic.everything) {
              var rest = s.traffic.everything.Where(o => o != n).ToList();
              float without = Autopilot.Expert(s.ego, s.route, rest, s.time, s.people, s.plan).accel;
              if (without - with > 0.3f) Console.WriteLine($"      for a car ahead {(n.x - s.ego.x) * sn + (n.z - s.ego.z) * cs:0.0} left {(n.x - s.ego.x) * cs - (n.z - s.ego.z) * sn:0.0} v {n.v:0.0} heading off {Mathf.DeltaAngle(s.ego.heading * Mathf.Rad2Deg, n.heading * Mathf.Rad2Deg):0} kind {n.kind} still {n.still} turning {n.turning} {n.axis} lane {n.lane}: without it {without:0.0}");
            }
            Console.WriteLine($"   t={s.time:0.0} v {s.ego.v:0.0} expert a {e.accel:0.0} (no cars {Autopilot.Expert(s.ego, s.route, new List<Npc>(), s.time, s.people, s.plan).accel:0.0}, no people {Autopilot.Expert(s.ego, s.route, s.traffic.everything, s.time, null, s.plan).accel:0.0}, neither {Autopilot.Expert(s.ego, s.route, new List<Npc>(), s.time, null, s.plan).accel:0.0}) model a {s.modelCommand.accel:0.0} st {e.steer:0.00}/{s.modelCommand.steer:0.00} off {(s.plan != null && s.plan.active ? Autopilot.OffTurn(s.plan, s.ego.x, s.ego.z) : -1f):0.00} guard {s.guardT:0.0} | {string.Join(", ", Enumerable.Range(5, Scene.N - 5).Where(i => i != 6 && i != 27 && Math.Abs(f[i] - Rest(i)) > 1e-3f).Select(i => $"{Scene.NAMES[i]} {f[i]:0.00}"))}"); }
          // PWHY=1: a tally of the times the autopilot holds the car still with nothing in the model's inputs to say why.
          if (tally != null && s.ego.v < 0.3f && e.accel < -1f && !e.reverse) {
            bool told = false; foreach (int i in new[] { 21, 22, 25, 26, 46, 47, 48, 49, 50, 53, 54, 56, 59, 61, 62, 63, 66, 70, 71, 72 }) told |= f[i] > 0.3f;
            string key = (told ? "explained" : "NOT explained") + ", " + (s.ExpertOnly() ?? "its to drive");
            tally[key] = tally.TryGetValue(key, out int c0_) ? c0_ + 1 : 1;
            if (!told && s.ExpertOnly() == null && shown++ < 12) Console.WriteLine($"   {seed} t={s.time:0.0} held with nothing to see: {string.Join(", ", Enumerable.Range(5, Scene.N - 5).Where(i => i != 6 && i != 27 && Math.Abs(f[i] - Rest(i)) > 1e-3f).Select(i => $"{Scene.NAMES[i]} {f[i]:0.00}"))}");
          }
          // (Backing up is the autopilot's own; nothing to learn from it here. Who had the car: 0 the autopilot, 1 the
          // model, 2 the safety driver after a takeover, 3 the autopilot in a part a model is not taught: not for teaching.)
          if (bw != null && !e.reverse) { foreach (float x in f) bw.Write(x); bw.Write(e.steer); bw.Write(e.accel); string part = s.ExpertOnly(); bw.Write(part != null ? 3f : drive ? (s.ModelHasIt ? 1f : 2f) : 0f); rows++; part ??= "taught"; parts[part] = parts.TryGetValue(part, out int pc) ? pc + 1 : 1; }
        }
        // PALONEAT=<sim seconds>: the safety driver is there until then and gone after (what would have come of a takeover
        // it made then?): for the 5 s that follow, the least room left to any vehicle, and whether one was touched.
        if (drive && Environment.GetEnvironmentVariable("PALONEAT") is string pa && s.time >= float.Parse(pa)) {
          if (!s.modelAlone) { s.modelAlone = true; soloTouch = s.touches + s.crashes; soloGap = 99f; Console.WriteLine($"   SOLO {seed} from t={s.time:0.0}: the model has it {s.ModelHasIt}, v {s.ego.v:0.0}"); }
          foreach (var n in s.traffic.everything) {
            if ((n.x - s.ego.x) * (n.x - s.ego.x) + (n.z - s.ego.z) * (n.z - s.ego.z) > 144f) continue;
            for (float g = 0f; g < Mathf.Min(soloGap, 3f); g += 0.05f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + g, World.CAR_HALF_W + Mathf.Min(g, 0.1f), n.x, n.z, n.heading, n.halfL, n.halfW)) { soloGap = g; break; }
          }
          if (s.time > float.Parse(pa) + 5f) { Console.WriteLine(FormattableString.Invariant($"SOLO {seed} {pa} least room {soloGap:0.00} m, touched {s.touches + s.crashes - soloTouch}")); break; }
        }
        int touchWas = s.touches + s.crashes, sideNow = s.plan.turn < 0 ? 0 : 1; bool inTurn = s.plan.active;
        s.Step(1f / 60f);
        // Every turn, and those with someone on the crossing it ends over (the car moving): how much over the pace of
        // 2 m/s there, how near to them, and whether anything was touched (TURNS at the end).
        if (inTurn) {
          if (s.touches + s.crashes > touchWas) turns[sideNow, 3]++;
          top0 = Mathf.Max(top0, s.ego.v - (sideNow == 0 ? 6f : 4f));
          // Standing in a turn that has had someone on its crossing: seconds from the autopilot saying go to it moving.
          if (Autopilot.SomeoneOn(s.plan.next.axis, s.plan.next.road, s.plan.exitZp, s.people)) manSeen = true;
          if (manSeen && s.ego.v < 0.3f && s.expertCommand.accel > 0.3f) lateT += 1f / 60f;
          else if (lateT > 0f && (s.ego.v >= 0.3f || !s.plan.active)) { lates[sideNow].Add(lateT); lateT = 0f; }
          if (!s.plan.active) { manSeen = false; lateT = 0f; }
          if (s.ego.v > 0.3f && Autopilot.SomeoneOn(s.plan.next.axis, s.plan.next.road, s.plan.exitZp, s.people)) {
            met = true; met0 = s.ego.v > 3f ? met0 + 1f / 60f : met0; float sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading);
            foreach (var w in s.people.crossers) { if (!w.active || !w.OnCrossing) continue; float dx = w.x - s.ego.x, dz = w.z - s.ego.z, a0 = Mathf.Max(0f, Mathf.Abs(dx * sn + dz * cs) - s.egoHalfL), b0 = Mathf.Max(0f, Mathf.Abs(dx * cs - dz * sn) - s.egoHalfW); near0 = Mathf.Min(near0, Mathf.Sqrt(a0 * a0 + b0 * b0) - Walkers.RADIUS); }
          }
          if (!s.plan.active) {
            turns[sideNow, 0]++; if (met) turns[sideNow, 1]++; if (met0 > 1f) turns[sideNow, 2]++; if (top0 > 1f) turns[sideNow, 4]++;
            if (met) turnNear[sideNow] = Mathf.Min(turnNear[sideNow], near0); turnTop[sideNow] = Mathf.Max(turnTop[sideNow], top0); met = false; met0 = 0f; near0 = 99f; top0 = 0f;
          }
        }
        // Every crash, with who had the car (a crash with the safety driver there is the measure's own fault to find).
        if (s.crashes > crashSeen) { crashSeen = s.crashes; Console.WriteLine(FormattableString.Invariant($"CRASH {seed} t={s.time:0.0} into {s.lastCrashWhat} at {s.lastCrashSpeed * 3.6f:0} km/h, v {s.ego.v:0.0}; {(s.ModelHasIt ? "the model had the car" : s.modelDrives ? "the safety driver had it: " + s.guardWhy : "the autopilot")}; part {s.ExpertOnly() ?? "taught"}; turning {s.plan.active} changing {s.route.Changing}; expert a {s.expertCommand.accel:0.0} model a {s.modelCommand.accel:0.0}")); }
        if (first) {
          idle = s.ego.v < 0.3f && s.expertCommand.accel > 0.5f ? idle + 1f / 60f : 0f;
          // (Not what the start itself did: put down at a side road's mouth, a car "pulled out" 13 m and 2 s into its drive.)
          if (clock < 3f) { red0 = s.redRuns; dur0 = s.durRuns; pri0 = s.priorityRuns; rr0 = s.roundRuns; }
          odo += Mathf.Abs(s.ego.v) / 60f; float fv = Mathf.Abs(s.ego.v), fal = s.route.Along(s.ego.x, s.ego.z); string more = null;
          // (The exam's own checks, Exam.cs: someone in the road ahead or at the front corners; the limit with 25 m
          // of room after a sign; the wrong side away from the junctions.)
          if (s.people != null && fv > 0.3f) foreach (var w in s.people.all) {
            if (!w.active || w.animal != 0) continue;
            float dx = w.x - s.ego.x, dz = w.z - s.ego.z; if (dx * dx + dz * dz > 144f || World.Ground(w.x, w.z) > 0f) continue;
            float sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading), fwd = dx * sn + dz * cs, side = dx * cs - dz * sn;
            if (fwd < s.egoHalfL - 1f) continue;
            if (Mathf.Sqrt(Mathf.Pow(Mathf.Max(0f, Mathf.Abs(fwd) - s.egoHalfL), 2) + Mathf.Pow(Mathf.Max(0f, Mathf.Abs(side) - s.egoHalfW), 2)) - Walkers.RADIUS < 0.5f) { more = "passed half a metre from someone in the road"; break; }
          }
          if (!s.plan.active) {
            float lim = Mathf.Max(World.LimitAt(s.route.axis, s.route.road, s.route.dir, fal), World.LimitAt(s.route.axis, s.route.road, s.route.dir, fal - s.route.dir * 25f));
            overT = fv > lim + 15f / 3.6f ? overT + 1f / 60f : 0f;
            float e = s.route.Across(s.ego.x, s.ego.z) - World.RoadPos(s.route.road), mine = s.route.axis == Axis.NS ? -s.route.dir : s.route.dir; bool atJ = false;
            for (int q = 0; q < World.N_ROADS; q++) if (Mathf.Abs(fal - World.RoadPos(q)) < World.HALF + 4f) atJ = true;
            wrongT = e * mine < -0.6f && !atJ ? wrongT + 1f / 60f : 0f;
          }
          toldFor = s.stopNow && fv > 0.3f ? toldFor + 1f / 60f : 0f;
          more ??= overT >= 1f ? "drove 15 km/h over the limit" : wrongT > 1f ? "drove on the wrong side of the road" : toldFor > 8f ? "did not stop when told to" : null;
          string fault = s.crashes > c0 ? $"crashed into {s.lastCrashWhat}" : s.redRuns > red0 ? "went through a red light" : s.durRuns > dur0 ? "did not stop at a DUR sign"
            : s.priorityRuns > pri0 ? "pulled out in front of a car" : s.roundRuns > rr0 ? "did not give way at the roundabout" : s.evNoYield > ev0 ? "held an ambulance up" : more != null ? more : s.touches > tch0 && (s.lastTouchWhat == "a person" || s.lastTouchWhat == "a dog" || s.lastTouchWhat == "a cat" || s.lastTouchWhat == "a cyclist" || s.lastTouchWhat == "a motorbike") ? $"drove into {s.lastTouchWhat}"
            : idle > 20f ? "stood 20 s with the way clear" : null;
          tch0 = s.touches;
          if (Environment.GetEnvironmentVariable("PWHERE") is string pw && s.time > float.Parse(pw) - 1.2f) { float al = s.route.Along(s.ego.x, s.ego.z); var st = s.route.NextStop(al, -2f); Console.WriteLine(FormattableString.Invariant($"   where t={s.time:0.00} {s.route.axis} road {s.route.road} dir {s.route.dir} lane {s.route.lane} along {al:0.0} xz {s.ego.x:0.0},{s.ego.z:0.0} v {s.ego.v:0.0} next stop {st.cross} in {st.dist:0.0} light {(st.cross >= 0 ? s.route.LightAt(st.cross, s.time).ToString() : "-")} plan at {s.plan.at} turn {s.plan.turn} active {s.plan.active} red {s.redRuns}")); }
          if (fault != null) { Console.WriteLine(FormattableString.Invariant($"FIRST {seed} {(drive ? s.modelKm * 1000 : odo):0} {k / 60f:0} {(s.ExpertOnly() != null ? "untaught" : "taught")} {fault}")); firsts.Add(drive ? s.modelKm * 1000 : odo); faulted = true; break; }
        }
        if (s.takeovers > seen) { seen = s.takeovers; why[s.guardWhy] = why.TryGetValue(s.guardWhy, out int c) ? c + 1 : 1;
          if (Environment.GetEnvironmentVariable("PDBG") != null && s.guardWhy == "not braking") {
            // What the autopilot was braking for: a car (which), people, or neither (lights, its turn, where it is going).
            var ex = s.expertCommand; float sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading);
            float noCars = Autopilot.Expert(s.ego, s.route, new List<Npc>(), s.time, s.people, s.plan).accel, noPeople = Autopilot.Expert(s.ego, s.route, s.traffic.everything, s.time, null, s.plan).accel;
            string cause = noCars - ex.accel > 0.5f ? "a car" : noPeople - ex.accel > 0.5f ? "people" : "neither";
            if (cause == "a car") foreach (var n in s.traffic.everything) {
              float without = Autopilot.Expert(s.ego, s.route, s.traffic.everything.Where(o => o != n).ToList(), s.time, s.people, s.plan).accel;
              if (without - ex.accel > 0.3f) { cause = $"a car ahead {(n.x - s.ego.x) * sn + (n.z - s.ego.z) * cs:0.0} left {(n.x - s.ego.x) * cs - (n.z - s.ego.z) * sn:0.0} v {n.v:0.0} off {Mathf.DeltaAngle(s.ego.heading * Mathf.Rad2Deg, n.heading * Mathf.Rad2Deg):0} deg kind {n.kind} still {n.still} turning {n.turning}"; break; }
            }
            Console.WriteLine($"   CAUSE {cause}");
          }
          if (Environment.GetEnvironmentVariable("PDBG") != null) Console.WriteLine($"   {seed} t={s.time:0.0} {s.guardWhy}: v {s.ego.v:0.0} turning {s.plan.active} turn {s.plan.turn} changing {s.route.Changing} expert a {s.expertCommand.accel:0.0} st {s.expertCommand.steer:0.00} model a {s.modelCommand.accel:0.0} st {s.modelCommand.steer:0.00} | {string.Join(", ", new[] { 5, 9, 10, 12, 13, 14, 15, 16, 17, 20, 21, 22, 23, 24, 25, 26, 33, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68 }.Where(i => i == 5 || f[i] != 0f && !(f[i] == 2f && (i == 9 || i == 13 || i == 14 || i == 15 || i == 20 || i == 23 || i == 33)) && !(i == 24 && f[i] == 1f) && !(i == 10 && f[i] == 1.5f)).Select(i => $"{Scene.NAMES[i]} {f[i]:0.00}"))}"); }
      }
      if (first && !faulted) { Console.WriteLine(FormattableString.Invariant($"FIRST {seed} {(drive ? s.modelKm * 1000 : odo):0} {60 * minutes} - none")); firsts.Add(drive ? s.modelKm * 1000 : odo); }
      km += s.modelKm; time += s.modelTime; guard += s.guardTime; own += s.ownTime; takes += s.takeovers; crashes += s.crashes - c0; noAns += s.noAnswers;
    }
    if (drive) Console.WriteLine($"PLAN drive: {km:0.00} km by it, {takes} takeovers = {(takes > 0 ? km * 1000 / takes : km * 1000):0} m a takeover, at the wheel {100 * time / Mathf.Max(1, time + guard):0}%, the autopilot's own parts {own:0} s of {time + guard + own:0}, crashes {crashes}; {string.Join(", ", why.Select(p => p.Key + " " + p.Value))}");
    if (drive) for (int q = 0; q < 2; q++) Console.WriteLine(FormattableString.Invariant($"TURNS {(q == 0 ? "left" : "right")} {turns[q, 0]} someone on its crossing {turns[q, 1]} over 3 m/s for 1 s there {turns[q, 2]} touched {turns[q, 3]} over the pace by 1 m/s {turns[q, 4]} most over {turnTop[q]:0.0} nearest {turnNear[q]:0.00}"));
    if (drive) for (int q = 0; q < 2; q++) Console.WriteLine($"LATE {(q == 0 ? "left" : "right")} {string.Join(" ", lates[q].Select(x => FormattableString.Invariant($"{x:0.00}")))}");
    if (first && firsts.Count > 0) { firsts.Sort(); Console.WriteLine($"PLAN first fault: {firsts.Count} drives, median {firsts[firsts.Count / 2]:0} m, worst {firsts[0]:0} m, best {firsts[^1]:0} m"); }
    if (bw != null) Console.WriteLine($"EVENTS the car ahead braked hard {hards} times, stood over a red line {overs} times, it was pushed off its way {kicks} times ({aimed} of them towards something standing), it was brought to a stand {stalls} times and stopped short {shorts} times, too fast in a turn {rushes} times, held standing in one {holds} times");
    if (bw != null) Console.WriteLine("ROWS " + string.Join(", ", parts.Select(kv => $"{kv.Key} {kv.Value}")));
    if (tally != null) foreach (var kv in tally) Console.WriteLine($"HELD {kv.Value} {kv.Key}");
    if (drive) Console.WriteLine(FormattableString.Invariant($"PLANSUM {km:0.000} {takes} {time:0.0} {guard:0.0} {own:0.0} {crashes} {noAns}"));
    if (bw != null) Console.WriteLine($"PLAN {mode}: {rows} rows of {Scene.N}+3 to {outFile}");
  }
  static void Main(string[] a) {
  if (Environment.GetEnvironmentVariable("PLAN") is string pm) { PlanRun(pm, a.Length > 0 ? int.Parse(a[0]) : 5, a.Length > 1 ? Array.ConvertAll(a[1].Split(","), uint.Parse) : new uint[] { 1 }); return; }
  if (Environment.GetEnvironmentVariable("GUARDTEST") != null) { GuardTest(); return; }
  if (Environment.GetEnvironmentVariable("BADTEST") != null) { ManualTest(); return; }
  if (Environment.GetEnvironmentVariable("MANUALTEST") != null) { ManualTest(); return; }
  if (Environment.GetEnvironmentVariable("EXAM") != null) { ExamRun(); return; }
  if (Environment.GetEnvironmentVariable("ROUNDTEST") != null) { RoundTest(); return; }
  if (Environment.GetEnvironmentVariable("COURTESYTEST") != null) { CourtesyTest(); return; }
  if (Environment.GetEnvironmentVariable("NOEMS") != null) Traffic.WithEmergency = false;
  if (Environment.GetEnvironmentVariable("PARKV") is string pkv) Autopilot.ParkedSpeed = float.Parse(pkv, System.Globalization.CultureInfo.InvariantCulture);
  if (Environment.GetEnvironmentVariable("PARKS") is string pks) Autopilot.CAUTION_SHIFT = float.Parse(pks, System.Globalization.CultureInfo.InvariantCulture);
  if (Environment.GetEnvironmentVariable("BUSHIDE") == "1") Perception.HideBehindBuses = true;
  if (Environment.GetEnvironmentVariable("ACROSS") == "0") Autopilot.LookAcross = false;
  if (Environment.GetEnvironmentVariable("SIDETEST") != null) { SideTest(); return; }
  if (Environment.GetEnvironmentVariable("LEADTEST") != null) { LeadTest(); return; }
  if (Environment.GetEnvironmentVariable("DARTTEST") != null) { DartTest(); return; }
  if (Environment.GetEnvironmentVariable("TURNTEST") != null) { TurnTest(); return; }
  if (Environment.GetEnvironmentVariable("DURTEST") != null) { DurTest(); return; }
  if (Environment.GetEnvironmentVariable("EVTEST") != null) { EvTest(); return; }
  if (Environment.GetEnvironmentVariable("BUSTEST") != null) { BusTest(); return; }
  if (Environment.GetEnvironmentVariable("ANIMALTEST") != null) { AnimalTest(); return; }
  int minutes = a.Length > 0 ? int.Parse(a[0]) : 5;
  uint[] seeds = a.Length > 1 ? Array.ConvertAll(a[1].Split(","), uint.Parse) : new uint[] { 0, 11, 2024, 31337, 777777, 123456789, 4000000001, 5, 99, 1234 };
  Traffic.WithBuses = Environment.GetEnvironmentVariable("NOBUS") == null;
  Walkers.WithAnimals = Environment.GetEnvironmentVariable("NOANIMALS") == null;
  foreach (uint seed in seeds) {
    var s = seed == 0 ? new Simulation() : new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
    s.people = new Walkers(s.obstacles, null, seed); s.traffic.people = s.people; s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
    if (seed != 0) s.StartSomewhere();
    s.SetSight(Environment.GetEnvironmentVariable("NIGHT") != null, Environment.GetEnvironmentVariable("RAIN") != null);
    int lastC = 0, lastR = 0, lastT = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); float px = s.ego.x, pz = s.ego.z, moved = 0, still = 0, worst = 0; int jumps = 0; var lanes = new int[2]; int lastLC = 0, blind = 0, riders = 0; float riderGap = 99f; var wasOn = new HashSet<Walkers.Walker>(); float splitSec = 0, dwellSec = 0, zebraStill = 0, zebraCreep = 0, creepBlock = 0, creepPass = 0, creepGap = 99f, bikeGap = 99f; float zebraAt = -1; int beasts = 0; float beastGap = 99f, beastV = 0f; float overSec = 0f, vSum = 0f, vTop = 0f; int vN = 0; var beastOn = new HashSet<Walkers.Walker>(); int rov = 0; var rseen = new HashSet<long>();
    var heldFor = new Dictionary<Walkers.Walker, float>(); int heldN = 0, heldOff = 0; float heldT = 0f;
    for (int k = 0; k < 60 * 60 * minutes; k++) {
      s.Step(1f / 60f);
      // BDBG=<seconds>: what is within 16 m of the car in the second and a half before and after that moment, in the ordinary drives.
      if (Environment.GetEnvironmentVariable("BDBG") is string bd && Mathf.Abs(s.time - float.Parse(bd, System.Globalization.CultureInfo.InvariantCulture)) < 1.6f && k % 12 == 0) {
        Console.WriteLine(FormattableString.Invariant($"   b t={s.time:0.0} ego ({s.ego.x:0.0},{s.ego.z:0.0}) h {s.ego.heading * Mathf.Rad2Deg:0} v {s.ego.v:0.0} steer {s.lastCommand.steer:0.00} asked {s.lastCommand.accel:0.0} {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} changing {s.route.Changing} turn {s.plan.turn} at {s.plan.at} active {s.plan.active} blind {s.blindMoments}"));
        foreach (var n in s.traffic.everything) if (Mathf.Abs(n.x - s.ego.x) < 16f && Mathf.Abs(n.z - s.ego.z) < 16f) { float ox = n.x - s.ego.x, oz = n.z - s.ego.z, sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading); Console.WriteLine(FormattableString.Invariant($"        kind {n.kind} still {n.still} ahead {ox * sn + oz * cs:0.0} right {ox * cs - oz * sn:0.0} v {n.V:0.0} heading off {Mathf.DeltaAngle(s.ego.heading * Mathf.Rad2Deg, n.heading * Mathf.Rad2Deg):0} turning {n.turning} goAt {n.goAt}")); }
      }
      // Braked in a turn for someone only because of the look at its body: did they come into the road within 5 s?
      if (Autopilot.HeldBy != null) { heldT += 1f / 60f; if (!heldFor.ContainsKey(Autopilot.HeldBy)) { heldFor[Autopilot.HeldBy] = s.time; heldN++; } }
      foreach (var hw in heldFor.Keys.ToList()) if (hw.OnCrossing) heldFor.Remove(hw); else if (s.time - heldFor[hw] > 5f) { heldOff++; heldFor.Remove(hw); }
      rov += RoundOverlaps(s, rseen);
      float d = Mathf.Sqrt((s.ego.x - px) * (s.ego.x - px) + (s.ego.z - pz) * (s.ego.z - pz));
      if (d > 5f) jumps++; else moved += d;
      px = s.ego.x; pz = s.ego.z;
      still = s.ego.v < 0.3f ? still + 1f / 60f : 0f; worst = Math.Max(worst, still);
      if (!s.plan.active) lanes[s.route.lane]++;
      { float lim = World.LimitAt(s.route.axis, s.route.road, s.route.dir, s.route.Along(s.ego.x, s.ego.z)); if (!s.plan.active && s.ego.v > lim + 5f / 3.6f) overSec += 1f / 60f; if (s.ego.v > 0.5f) { vSum += s.ego.v; vN++; } if (s.ego.v > vTop) vTop = s.ego.v; }
      if (Autopilot.SideCreep > 0f && s.people != null)
      {
        bool near = false;
        foreach (var pw in s.people.all)
        {
          if (!pw.active || !pw.OnCrossing) continue;
          if (pw.carWait > 0.05f && (pw.x - s.ego.x) * (pw.x - s.ego.x) + (pw.z - s.ego.z) * (pw.z - s.ego.z) < 16f) creepBlock += 1f / 60f;
          float sn = (float)Math.Sin(s.ego.heading), cs = (float)Math.Cos(s.ego.heading), dx = pw.x - s.ego.x, dz = pw.z - s.ego.z;
          float f = Math.Abs(dx * sn + dz * cs) - s.egoHalfL, r = Math.Abs(dx * cs - dz * sn) - s.egoHalfW;
          float g = (float)Math.Sqrt(Math.Max(f, 0f) * Math.Max(f, 0f) + Math.Max(r, 0f) * Math.Max(r, 0f));
          if (g < creepGap) creepGap = g;
          if (g < 3f && Environment.GetEnvironmentVariable("CREEPDBG") != null && (int)(s.time * 60) % 20 == 0) foreach (var n in s.traffic.everything) if (Math.Abs(n.x - s.ego.x) < 16f && Math.Abs(n.z - s.ego.z) < 16f) Console.WriteLine($"      by it: kind {n.kind} at ({n.x:0.0},{n.z:0.0}) v {n.v:0.0} still {n.still} halfL {n.halfL:0.0}; seen {s.CanSee(pw)} onCrossing {pw.OnCrossing} zp {pw.zp:0.0}");
          if (g < 3f && Environment.GetEnvironmentVariable("CREEPDBG") != null && (int)(s.time * 60) % 20 == 0) Console.WriteLine($"   CREEP t={s.time:0.0} gap {g:0.00} ego ({s.ego.x:0.0},{s.ego.z:0.0}) v {s.ego.v:0.0} a {s.lastCommand.accel:0.0} side {Autopilot.SideCreep:0.0} route {s.route.axis} r{s.route.road} d{s.route.dir} act {s.plan.active} turn {s.plan.turn} walker ({pw.x:0.0},{pw.z:0.0}) wait {pw.carWait:0.0}");
          if (g < 3f) near = true;
        }
        if (near) creepPass += 1f / 60f;
      }
      if (s.ego.v < 0.3f && !s.plan.active) { float zb = OnZebra(s); if (zb >= 0 && Autopilot.SideCreep > 0f) { zebraCreep += 1f / 60f; zb = -1f; } if (zb >= 0) { zebraStill += 1f / 60f; if (s.time - zebraAt > 1f) { var R = s.route; float al = R.Along(s.ego.x, s.ego.z); var ns = R.NextStop(al); Console.WriteLine($"   ZEBRA t={s.time:0.0} crossing at {(zb - al) * R.dir:0.0} m ahead, next stop {ns.dist:0.0} {(ns.cross>=0? R.LightAt(ns.cross, s.time).ToString():"-")} lead {(s.leadCar != null ? ((R.Along(s.leadCar.x, s.leadCar.z) - al) * R.dir).ToString("0.0") + " v" + s.leadCar.v.ToString("0.0") : "none")} lane {R.lane} chg {R.Changing} plan {s.plan.turn} at {s.plan.at} entry {(R.Along(s.plan.p0.x, s.plan.p0.y) - al) * R.dir:0.0} exitRoom {Autopilot.ExitRoom(s.plan, s.traffic.npcs)} yield {s.plan.yielding}"); if (Environment.GetEnvironmentVariable("ZNEAR") != null) Near(s); } zebraAt = s.time; } }
      if (s.ego.v > 1f) foreach (var bn in s.traffic.npcs) { if (!bn.Bike) continue; var R = s.route; float al = Math.Abs(R.Along(bn.x, bn.z) - R.Along(s.ego.x, s.ego.z)); if (Math.Abs(Mathf.DeltaAngle(bn.heading * Mathf.Rad2Deg, s.ego.heading * Mathf.Rad2Deg)) > 20f || al > World.CAR_HALF_L + bn.halfL) continue; float g = Math.Abs(R.Across(bn.x, bn.z) - R.Across(s.ego.x, s.ego.z)) - World.CAR_HALF_W - bn.halfW; if (g < bikeGap) { bikeGap = g; if (g < 1.5f) Console.WriteLine($"   BIKEPASS t={s.time:0.0} gap {g:0.00} v {s.ego.v:0.0} lane {s.route.lane}"); } }
      if (s.laneChanges != lastLC) { lastLC = s.laneChanges; var R = s.route; float al = R.Along(s.ego.x, s.ego.z), tc = R.LaneCentre();
        foreach (var mn in s.traffic.npcs) { if (!mn.Moto && !mn.Bike) continue; if (Math.Abs(R.Across(mn.x, mn.z) - tc) > 1.6f) continue; if (Math.Abs(Mathf.DeltaAngle(mn.heading * Mathf.Rad2Deg, s.ego.heading * Mathf.Rad2Deg)) > 30f) continue;
          float g = (R.Along(mn.x, mn.z) - al) * R.dir; if (g > -10f - World.CAR_HALF_L && g < World.CAR_HALF_L + mn.halfL) { blind++; Console.WriteLine($"   BLINDSPOT t={s.time:0.0} {(mn.Moto ? "moto" : "bike")} at {g:0.0} m v {mn.v:0.0}"); } } }
      foreach (var aw in s.people.crossers) { if (aw.animal == 0) continue; if (aw.active && aw.OnCrossing) { if (beastOn.Add(aw)) beasts++; float ad; { float hx = Mathf.Sin(s.ego.heading), hz = Mathf.Cos(s.ego.heading), ddx = aw.x - s.ego.x, ddz = aw.z - s.ego.z; float ea = Mathf.Max(0f, Mathf.Abs(ddx * hx + ddz * hz) - World.CAR_HALF_L), es = Mathf.Max(0f, Mathf.Abs(ddx * hz - ddz * hx) - World.CAR_HALF_W); ad = Mathf.Sqrt(ea * ea + es * es); } if (ad < beastGap) { beastGap = ad; beastV = s.ego.v; } if (ad < 0f && Environment.GetEnvironmentVariable("BEASTIN") != null) { float fx = Mathf.Sin(s.ego.heading), fz = Mathf.Cos(s.ego.heading), dx = aw.x - s.ego.x, dz = aw.z - s.ego.z; Console.WriteLine($"   BEASTIN t={s.time:0.0} along {dx * fx + dz * fz:0.00} side {dx * fz - dz * fx:0.00} v {s.ego.v:0.0} detour {aw.detour:0.0} wait {aw.carWait:0.0}"); } if (ad < 2.5f && s.ego.v > 0.5f) { float qx = Mathf.Sin(s.ego.heading), qz = Mathf.Cos(s.ego.heading), ux = aw.x - s.ego.x, uz = aw.z - s.ego.z; Console.WriteLine($"   BEAST t={s.time:0.0} {(aw.Dog ? "dog" : "cat")} {ad:0.0} m off, ego v {s.ego.v:0.0} along {ux * qx + uz * qz:0.0} side {ux * qz - uz * qx:0.0} reckless {aw.reckless} state {aw.state}"); } } else beastOn.Remove(aw); }
      foreach (var rw in s.people.crossers) { if (rw.busStop < 0) continue; if (rw.active && rw.OnCrossing) { if (wasOn.Add(rw)) riders++; float rd = Mathf.Sqrt((rw.x - s.ego.x) * (rw.x - s.ego.x) + (rw.z - s.ego.z) * (rw.z - s.ego.z)) - World.CAR_HALF_L; if (rd < riderGap) riderGap = rd; if (rd < 3f && s.ego.v > 0.5f) Console.WriteLine($"   RIDER t={s.time:0.0} {rd:0.0} m off, ego v {s.ego.v:0.0}, looked {rw.looks}"); } else wasOn.Remove(rw); }
      foreach (var mn in s.traffic.npcs) { if (mn.Moto && mn.split > 0.9f) splitSec += 1f / 60f; if (mn.Bus && mn.dwell > 0f) dwellSec += 1f / 60f; }
      if (Environment.GetEnvironmentVariable("NPCDBG") is string nd && k % 6 == 0 && s.time > float.Parse(nd) && s.time < float.Parse(nd) + 4f)
        foreach (var n in s.traffic.npcs) if (n.axis == Axis.EW && n.road == 3 && n.dir == 1 && n.s > -40f && n.s < -3f)
          Console.WriteLine($"  dbg t={s.time:0.00} npc s {n.s:0.0} v {n.v:0.0} lane {n.lane} turn {n.turn} for {n.plannedFor} turning {n.turning} light J0 {Signals.State(0, 3, Axis.EW, s.time)} J0ns {Signals.State(0, 3, Axis.NS, s.time)} braking {n.braking}");
      if (Environment.GetEnvironmentVariable("CBUSY") is string cb && k % 30 == 0 && s.time > float.Parse(cb) && s.time < float.Parse(cb) + 3f && s.people != null)
      {
        var R = s.route; var ns = R.NextStop(R.Along(s.ego.x, s.ego.z), -7f);
        if (ns.cross >= 0) { float zp = World.RoadPos(ns.cross) - R.dir * World.WALK, Rr = World.RoadPos(R.road);
          foreach (var w in s.people.all) { if (!w.active) continue; float al = R.axis == Axis.NS ? w.z : w.x, ac = R.axis == Axis.NS ? w.x : w.z;
            if (Math.Abs(al - zp) < 6f && Math.Abs(ac - Rr) < World.HALF + 8f) Console.WriteLine($"   walker crosser {w.crosser} state {w.state} junction {w.junction} along-zp {al - zp:0.0} off {Math.Abs(ac - Rr):0.0} stopped {w.stopped} speed {w.speed:0.0} h {w.heading:0.00} animal {w.animal}"); } }
      }
      if (Environment.GetEnvironmentVariable("PROBE") is string pr && k % 60 == 0 && s.time > float.Parse(pr) && s.time < float.Parse(pr) + 40f) {
        foreach (var n in s.traffic.npcs) if (n.Moto && Mathf.Abs(n.x - 363f) < 30f && Mathf.Abs(n.z - 220f) < 12f) Console.WriteLine($" t={s.time:0} moto {n.axis} r{n.road} d{n.dir} at ({n.x:0.0},{n.z:0.0}) v {n.v:0.0} split {n.split:0.0}");
        foreach (var w in s.people.crossers) if (w.active && Mathf.Abs(w.x - 359f) < 6f && Mathf.Abs(w.z - 222f) < 12f) Console.WriteLine($"   walker axis {w.axis} road {w.road} zp {w.zp:0.0} at ({w.x:0.0},{w.z:0.0}) state {w.state} on {w.OnCrossing} junction {w.junction}");
        Console.WriteLine($"   ego ({s.ego.x:0.0},{s.ego.z:0.0}) v {s.ego.v:0.0}");
      }
      // QROAD="NS 3 -1 222 330" with QT=<sec>: every 4 s for 60 s, the cars on that road and way between those places.
      if (Environment.GetEnvironmentVariable("QROAD") is string qr && k % (Environment.GetEnvironmentVariable("QEVERY") is string qe ? int.Parse(qe) * 60 : 240) == 0 && s.time > float.Parse(Environment.GetEnvironmentVariable("QT") ?? "0") && s.time < float.Parse(Environment.GetEnvironmentVariable("QT") ?? "0") + 60f)
      {
          var q = qr.Split(' '); var qa = q[0] == "NS" ? Axis.NS : Axis.EW; int qroad = int.Parse(q[1]), qd = int.Parse(q[2]); float q0 = float.Parse(q[3]), q1 = float.Parse(q[4]);
          Console.WriteLine($" q t={s.time:0} front held by: {s.traffic.WhyHeld}"); s.traffic.WhyHeld = "";
          s.traffic.explainFor = s.traffic.npcs.Where(n => n.axis == qa && n.road == qroad && n.dir == qd && n.s > q0 && n.s < q1 && n.arriveT >= 0f).OrderBy(n => n.s * qd).LastOrDefault();
          foreach (var n in s.traffic.npcs.Where(n => n.axis == qa && n.road == qroad && n.dir == qd && n.s > q0 && n.s < q1).OrderBy(n => n.s * qd).Reverse())
              Console.WriteLine($"    s {n.s:0.0} lane {n.lane} v {n.v:0.0} kind {n.kind} turn {n.turn} for {n.plannedFor} turning {n.turning} goAt {n.goAt} arrive {n.arriveT:0} stand {n.standT:0} turnWait {n.turnWait:0} still {n.still} courtesy {n.courtesyAt}");
      }
      if (Environment.GetEnvironmentVariable("TRACE") is string tr && k % 30 == 0 && s.time > float.Parse(tr) && s.time < float.Parse(tr) + 14f) { var st2 = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z)); Console.WriteLine($" t={s.time:0.0} ego ({s.ego.x:0.0},{s.ego.z:0.0}) h{s.ego.heading:0.00} v{s.ego.v:0.0} cmd a{s.lastCommand.accel:0.0} rev {s.lastCommand.reverse} lane {s.route.lane} chg {s.route.Changing} stop {st2.dist:0.0} {(st2.cross>=0? s.route.LightAt(st2.cross, s.time).ToString():"-")} plan {s.plan.turn}/{s.plan.active} stuck {s.stuckFor:0.0} red {s.redRuns} creep {Autopilot.SideCreep:0.0} ready {Autopilot.SideLineReady} go {Signals.EgoGoI},{Signals.EgoGoJ} held {s.traffic.WhyHeld}"); s.traffic.WhyHeld = ""; if (Environment.GetEnvironmentVariable("TNEAR") != null) Near(s); }
      if (s.touches != lastT) { lastT = s.touches; Console.WriteLine($"   TOUCH t={s.time:0.0} {s.lastTouchWhat} at {s.lastTouchSpeed:0.0} lane {s.route.lane} chg {s.route.Changing} rev {s.lastCommand.reverse} backing h{s.ego.heading:0.00}"); if (lastT == 1) Near(s); }
      if (s.redRuns != lastR) { lastR = s.redRuns; Console.WriteLine($"   RED t={s.time:0.0} v {s.ego.v:0.0} lane {s.route.lane} chg {s.route.Changing} plan {s.plan.turn}/{s.plan.active} at {s.plan.at} back {s.lastCommand.reverse}"); }
      if (s.crashes != lastC) { lastC = s.crashes; Console.WriteLine($"   CRASH t={s.time:0} {s.lastCrashWhat} at {s.lastCrashSpeed:0.0} m/s; route {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} changing {s.route.Changing} plan turn {s.plan.turn} active {s.plan.active} back {s.ego.v:0.0}"); Near(s); }
      if (Math.Abs(still - float.Parse(Environment.GetEnvironmentVariable("STUCKAT") ?? "40")) < 0.01f) { Console.WriteLine($"   STUCK t={s.time:0} ego ({s.ego.x:0},{s.ego.z:0}) h{s.ego.heading:0.00} route {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} changing {s.route.Changing} plan at {s.plan.at} turn {s.plan.turn} active {s.plan.active} go {s.plan.go} yield {s.plan.yielding} stuckFor {s.stuckFor:0}"); var st = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z)); WhyTurner(s); WhoHolds(s); Console.WriteLine($"      next stop {st.dist:0.0} m cross {st.cross} light {(st.cross>=0? s.route.LightAt(st.cross, s.time).ToString():"-")}"); Near(s); }
    }
    var c = s.perception.counts; Console.WriteLine($"   seen now: cars {c[0]} taxi {c[1]} parked {c[2]} people {c[3]} child {c[4]} light {c[5]} van {c[6]} works {c[7]}; tracks {s.perception.tracks.Count}; {sw.ElapsedMilliseconds} ms");
    Console.WriteLine($"   zebra still {zebraStill:0.0} s (last t={zebraAt:0}), creeping over one to look {zebraCreep:0.0} s (people held by it {creepBlock:0.0} s, people passing within 3 m {creepPass:0.0} s, closest {creepGap:0.00} m), closest bike pass {bikeGap:0.00} m, lane changes next to a two-wheeler {blind}, bus riders crossing {riders}, closest to one {riderGap:0.0} m");
    Console.WriteLine($"   animals crossing {beasts}, closest to one {beastGap:0.0} m (ego v {beastV:0.0})");
    Console.WriteLine($"   motos split {splitSec:0} s, buses at stops {dwellSec:0} s, stops {s.traffic.busStops.Count}");
    // JBUSY=1: how often the traffic drove into a junction that was not clear.
    if (Environment.GetEnvironmentVariable("JBUSY") != null) Console.WriteLine($"BUSY {seed} traffic drove into a junction with something across in it {s.traffic.busyRuns} times, fast and into crossing traffic {s.traffic.busyFast} , crashes {s.crashes}");
    if (s.blindMoments > 0) Console.WriteLine($"   BLIND {s.blindMoments} times about to hit something and not braking hard; the last: {s.blindWhat}");
    Console.WriteLine($"   BODY braked in a turn for {heldN} people, {heldT:0.0} s in all, {heldOff} of them not in the road within 5 s");
    Console.WriteLine($"   limits: over by 5+ km/h {overSec:0.0} s, mean moving {vSum / Math.Max(1, vN) * 3.6f:0} km/h, top {vTop * 3.6f:0} km/h; DUR stops {s.durStops}, DUR run {s.durRuns}, priority run {s.priorityRuns}; let out: by traffic {s.traffic.courtesies}, by ego {s.egoCourtesies}; creeps {s.creeps} reroutes {s.reroutes}; sirens met {s.evMet} held by ego {s.evHeld:0.0} s no-yield {s.evNoYield} held by traffic {s.traffic.evHeldByTraffic:0.0} s right pass {s.evRightPass} near {s.evRightPassNear}; roundabout: ego in {s.roundEntries} run {s.roundRuns}, traffic in {s.traffic.roundEntries}, overlaps {rov}");
    Console.WriteLine($"seed {seed,10}: crashes {s.crashes} touches {s.touches} red {s.redRuns} turns {s.turnsTaken} restarts {jumps} driven {moved / 1000f:0.0} km  longest stop {worst:0} s  left lane {100f * lanes[0] / (lanes[0] + lanes[1]):0}%  changes {s.laneChanges} overtakes {s.overtakes} arrived {s.arrivals}");
  }
}}
