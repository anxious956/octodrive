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
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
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
          Go(s);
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
  /// <summary>Gas and brake by turns: the car's own acceleration over half a second goes over 0.6 m/s2 one way, the other way and back within 4 s. Counted
  /// once each time, those under 3 m/s apart. Only counted: no limit is set on it.</summary>
  class Jolts {
    public int n, slow; readonly float[] past = new float[30]; int k; int sign; float t1 = -99f, t2 = -99f;
    public void Note(float v, float time, bool restart) {
      if (restart) { k = 0; sign = 0; t1 = t2 = -99f; }
      float a = k >= 30 ? (v - past[k % 30]) / 0.5f : 0f; past[k++ % 30] = v; int now = a > 0.6f ? 1 : a < -0.6f ? -1 : 0;
      if (Math.Abs(v) < 0.3f) { sign = 0; t1 = t2 = -99f; return; } // (standing: setting off again is no jolt)
      if (now == 0 || now == sign) return;
      if (sign != 0) { if (time - t2 < 4f) { if (v < 3f) slow++; else n++; t2 = -99f; } else t2 = time; }
      sign = now;
    }
  }
  static readonly bool JWHY = Environment.GetEnvironmentVariable("JWHY") != null; static readonly List<string> jw = new List<string>(); // JWHY=1: what was asked of the pedal before each jolt
  static uint[] Seeds3() => (Environment.GetEnvironmentVariable("SEEDS") ?? "11,2024,5").Split(',').Select(uint.Parse).ToArray();
  // Where it comes to a stand at a red light's line and at a side road's: its nose this far short of the line (under 0: over it).
  static readonly List<float>[] atLine = { new List<float>(), new List<float>() }; static float lineV = 9f;
  static void NoteLine(Simulation s, bool its) {
    float v = Math.Abs(s.ego.v), was = lineV; lineV = v; if (!its || v >= 0.05f || was < 0.05f || s.plan.active) return;
    var stop = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z), -3f); if (stop.cross < 0 || stop.dist > 3f) return;
    int i = s.route.axis == Axis.NS ? s.route.road : stop.cross, j = s.route.axis == Axis.NS ? stop.cross : s.route.road;
    if (Signals.SideRoad(s.route.axis, s.route.road, stop.cross, out _)) { if (Autopilot.SideCreep <= 0f) atLine[1].Add(stop.dist); }
    else if (!Signals.Unlit(i, j) && s.route.LightAt(stop.cross, s.time) == OctoDrive.Light.Red) atLine[0].Add(stop.dist);
  }
  // Braking harder than 3 m/s2 with nothing in the inputs to brake for (no car, no one near, nothing that asks for braking, not
  // too fast): how often it begins, whoever drives. What an old lesson with a hidden reason would teach.
  static readonly int[] emptyBrakes = new int[3]; static bool emptyWas; static readonly float[] emptyF = new float[Scene.N];
  // The autopilot backing up with the model at the wheel: no takeover is counted for it (a model is not taught it), so it is
  // counted here, and stood beside the takeovers. And did the car move within 6 s of it, once the way was clear for it?
  static int helps, helpStuck; static bool helpWas; static float helpAt = -1f, helpStill;
  static void NoteHelp(Simulation s) {
    if (!s.modelDrives) return; bool now = s.lastCommand.reverse;
    if (now && !helpWas) helps++; if (!now && helpWas) { helpAt = s.time; helpStill = 0f; } helpWas = now;
    if (now || helpAt < 0f) return;
    if (Mathf.Abs(s.ego.v) > 1f || s.time > helpAt + 30f) helpAt = -1f;
    else if (s.expertCommand.accel > 0.5f && (helpStill += 1f / 60f) > 6f) { helpStuck++; helpAt = -1f; }
  }
  // (Looked at every step, and a reason up to 0.3 s old counts: the answer stands for a fifth of a second, and the reason is often
  // gone one step into the braking. Until 2026-12-28 the inputs were looked at only after the braking had begun, and 72, its body
  // would meet a car in the turn, and 26, someone on the turn's crossing, were not in the list: most of what was counted was those.)
  static float emptyWhyAt = -9f; static Simulation emptySim;
  static readonly bool emptyTest = Environment.GetEnvironmentVariable("PEMPTY") != null; static int emptyPut = 0, emptyPutAt = -9999;
  static void NoteEmpty(Simulation s, bool its) {
    if (emptySim != s) { emptySim = s; emptyWhyAt = -9f; emptyWas = false; emptyPutAt = -9999; }
    bool now = false;
    if (its && s.ego.v > 0.5f) {
      var f = emptyF; Scene.Features(s, f);
      bool why = !(f[10] >= 1.49f && f[13] >= 1.99f && f[14] >= 1.99f && f[35] < 0.1f && f[43] < 0.1f && f[44] < 0.1f && f[57] < 1.1f && f[62] < 0.5f && f[26] < 0.5f);
      foreach (int k in new[] { 36, 37, 38, 39, 40, 41, 42, 45, 46, 47, 49, 51, 52, 54, 55, 58, 69, 70, 71, 72, 75, 80 }) if (f[k] > 0.1f) why = true;
      if (why) emptyWhyAt = s.time;
      now = s.lastCommand.accel < -3f && s.ego.v > 1f && s.time - emptyWhyAt > 0.3f;
    }
    if (now && !emptyWas) { var es = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z), -3f); emptyBrakes[s.plan.active ? 0 : es.cross >= 0 && es.dist < 25f && Signals.SideRoad(s.route.axis, s.route.road, es.cross, out _) ? 1 : 2]++; if (Environment.GetEnvironmentVariable("PDBG") != null) Console.WriteLine(FormattableString.Invariant($"   EMPTY t={s.time:0.0} v {s.ego.v:0.0} asked {s.lastCommand.accel:0.0}, the autopilot {s.expertCommand.accel:0.0}, in a turn {s.plan.active} | ") + string.Join(", ", Enumerable.Range(5, Scene.N - 5).Where(i => i != 6 && i != 27 && Math.Abs(emptyF[i] - Rest(i)) > 1e-3f).Select(i => $"{Scene.NAMES[i]} {emptyF[i]:0.00}"))); }
    emptyWas = now;
  }
  // One step, and with it, in every test and every drive: does a corner of the ego's body stand over the pavement (not the parking
  // bays) or the roundabout's island? How often, and the furthest in, for the autopilot (0) and for a model at the wheel (1).
  static readonly int[] kerbs = new int[2], kerbs10 = new int[2]; static readonly float[] kerbMost = new float[2]; static readonly string[] kerbWhere = { "", "" };
  static Simulation kerbSim; static float kerbNow; static int kerbWho; static string kerbAt = "";
  static float OverKerb(Simulation s) {
    float most = 0f, sin = Mathf.Sin(s.ego.heading), cos = Mathf.Cos(s.ego.heading);
    for (int q = 0; q < 4; q++) {
      float a = (q < 2 ? 1f : -1f) * World.CAR_HALF_L, b = (q % 2 == 0 ? 1f : -1f) * World.CAR_HALF_W, x = s.ego.x + sin * a + cos * b, z = s.ego.z + cos * a - sin * b;
      var c = Round.Centre; most = Mathf.Max(most, Round.ISLAND - Mathf.Sqrt((x - c.x) * (x - c.x) + (z - c.y) * (z - c.y)));
      if (World.Ground(x, z) <= 0f) continue;
      float lx = Mathf.Repeat(x - World.HALF, World.PITCH), lz = Mathf.Repeat(z - World.HALF, World.PITCH);
      most = Mathf.Max(most, Mathf.Min(Mathf.Min(lx, World.BLOCK - lx), Mathf.Min(lz, World.BLOCK - lz)));
    }
    return most;
  }
  static void KerbEnd() {
    if (kerbNow <= 0f) return;
    kerbs[kerbWho]++; if (kerbNow > 0.1f) kerbs10[kerbWho]++;
    if (kerbNow > kerbMost[kerbWho]) { kerbMost[kerbWho] = kerbNow; kerbWhere[kerbWho] = kerbAt; }
    kerbNow = 0f;
  }
  static void Go(Simulation s) {
    if (s != kerbSim) { KerbEnd(); kerbSim = s; }
    s.Step(1f / 60f);
    float over = OverKerb(s); if (over <= 0f) { KerbEnd(); return; }
    if (over > kerbNow) { kerbNow = over; kerbWho = s.modelDrives && s.guardT <= 0f ? 1 : 0; kerbAt = FormattableString.Invariant($"t={s.time:0.0} ego ({s.ego.x:0.0},{s.ego.z:0.0}) h {s.ego.heading * Mathf.Rad2Deg:0} v {s.ego.v:0.0} {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} turn {(s.plan.active ? s.plan.turn : 0)}{(s.lastCommand.reverse ? " backing" : "")}"); }
  }
  static void SayKerbs() {
    KerbEnd(); if (kerbSim == null) return;
    for (int w = 0; w < 2; w++) if (w == 0 || kerbs[w] > 0) Console.WriteLine(FormattableString.Invariant($"KERB {(w == 0 ? "auto" : "model")} {kerbs[w]} {kerbs10[w]} {kerbMost[w]:0.00} | times a corner of the body was over the kerb, over 10 cm, furthest (m) {kerbWhere[w]}"));
  }
  static void SayLines() {
    if (kerbSim != null && kerbSim.looksAgain > 0) Console.WriteLine($"LOOKSAGAIN {kerbSim.looksAgain}");
    Console.WriteLine($"HELPS {helps} stuck {helpStuck}");
    Console.WriteLine($"EMPTYBRAKE {emptyBrakes.Sum()} turn {emptyBrakes[0]} side {emptyBrakes[1]} straight {emptyBrakes[2]}");
    if (emptyTest) Console.WriteLine($"EMPTYTEST put in {emptyPut}, counted {emptyBrakes.Sum()}");
    for (int q = 0; q < 2; q++) if (atLine[q].Count > 0) Console.WriteLine(FormattableString.Invariant($"LINE {(q == 0 ? "red" : "side")} {atLine[q].Count} sum {atLine[q].Sum():0.00} least {atLine[q].Min():0.00} most {atLine[q].Max():0.00} over {atLine[q].Count(x => x < 0f)}"));
  }
  // Where the inner lane ends before the roundabout, staged: MERGETEST=<n>[,<first>] ./h.exe   (alone)
  // Four kinds by turns: the ego in the lane that ends and a queue of cars beside it; the same with motorcycles; the ego in the
  // lane that goes on and the queue in the one that ends; the same with motorcycles. As the ego starts to move over, the
  // motorcycles standing within 8 m behind it set off (at 2.5 m/s). Through: 10 m past the roundabout's middle within 90 s.
  static void MergeTest() {
    Traffic.WithBuses = false; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("MERGETEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 8000; bool dbg = Environment.GetEnvironmentVariable("TDBG") != null; string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet();
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0; // (for teaching)
    var ran = new int[4]; var thr = new int[4]; var tch = new int[4]; var crs = new int[4]; var kicked = new int[4]; float most = 0f; int locks = 0;
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
      var rnd = new System.Random(c); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
      int kind = c % 4; bool egoEnds = kind < 2, motos = kind % 2 == 1; int lane = egoEnds ? 1 : 0;
      Axis axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; int road = axis == Axis.NS ? Round.I : Round.J, k = Round.CrossOf(axis, road), dir = rnd.Next(2) * 2 - 1; float J = World.RoadPos(k);
      s.route = new Route { axis = axis, road = road, dir = dir, lane = egoEnds ? 0 : 1 }; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      s.traffic.npcs.RemoveAll(o => o.axis == axis && o.road == road && Math.Abs(o.s - J) < 75f || o.kind == Npc.VAN || o.kind == Npc.WORKS);
      s.traffic.everything.RemoveAll(o => o.axis == axis && o.road == road && Math.Abs(o.s - J) < 75f || o.kind == Npc.VAN || o.kind == Npc.WORKS);
      float to = R(29f, 50f), start = J - dir * to; var p = s.route.Point(start); s.PlaceEgo(p.x, p.y, s.route.Heading(), R(0f, 4f)); Autopilot.PlanTurn(s.plan, s.route, k, 0);
      var cars = s.traffic.npcs.Where(o => o.kind == Npc.CAR).Take(7).ToList(); var bikes = s.traffic.npcs.Where(o => o.Moto).Take(3).ToList();
      float at = R(18f, 24f), last = 0f; int bi = 0, ci = 0; var mine = new List<Npc>();
      while (at < 62f && ci < cars.Count) {
        Npc o = motos && bi < bikes.Count && mine.Count > 0 && rnd.Next(3) == 0 ? bikes[bi++] : cars[ci++];
        at += last > 0f ? last + o.halfL + R(0.3f, 5f) : 0f; last = o.halfL; if (at > 62f) break;
        o.axis = axis; o.road = road; o.dir = dir; o.lane = lane; o.laneFrom = -1; o.laneT = 1f; o.turn = 0; o.turning = false; o.plannedFor = -1; o.goAt = -1; o.arriveT = -1f; o.courtesyAt = -1; o.waited = 0f; o.pull = 0f;
        o.split = o.Moto && rnd.Next(2) == 0 ? 1f : 0f; o.s = J - dir * at; o.v = R(0f, 3f); o.Place(); mine.Add(o);
      }
      int t0 = s.touches, c0 = s.crashes; float began = s.time, still = 0f, worst = 0f; bool kick = false, through = false; var stood = new Dictionary<Npc, float>(); string why = "";
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      for (int f = 0; f < 60 * 90; f++) {
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        // For teaching, pushed off its line now and then: a driver alone gets there by its own small errors, the autopilot never does.
        if (bw != null && f > 0 && f % 240 == 0 && s.ego.v > 1.5f && rnd.Next(2) == 0) s.ego.heading += R(3f, 7f) * Mathf.Deg2Rad * (rnd.Next(2) * 2 - 1);
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++; }
        Go(s);
        still = s.ego.v < 0.1f ? still + 1f / 60f : 0f; if (still > worst) { worst = still; if (still > 20f && why == "") why = WhyStands(s); }
        if (!kick && s.route.Changing) { kick = true; bool any = false; foreach (var o in mine) if (o.Moto && o.v < 0.3f && o.lane == 1) { float g = (s.route.Along(s.ego.x, s.ego.z) - o.s) * dir; if (g > 0f && g < 8f) { o.v = 2.5f; any = true; } } if (any) kicked[kind]++; }
        if (dbg && f % 60 == 0) { Console.WriteLine($"   t={s.time - began:0} ego v {s.ego.v:0.0} reverse {s.lastCommand.reverse} asked {s.lastCommand.accel:0.0} gone {(s.route.Changing ? (s.route.Along(s.ego.x, s.ego.z) - s.route.changeAt) * dir : -1f):0.0} of {s.route.changeLen:0.0} h {Mathf.DeltaAngle(s.ego.heading * Mathf.Rad2Deg, s.route.Heading() * Mathf.Rad2Deg):0} {WhyStands(s)}"); if (Environment.GetEnvironmentVariable("TDBG") == "2") foreach (var o in s.traffic.npcs) if (o.axis == axis && o.road == road && o.dir == dir && Math.Abs(o.x - s.ego.x) + Math.Abs(o.z - s.ego.z) < 16f) Console.WriteLine(FormattableString.Invariant($"        kind {o.kind} lane {o.lane} {(o.s - s.route.Along(s.ego.x, s.ego.z)) * dir:0.0} m on, v {o.v:0.0} split {o.split:0.0} stood {o.standT:0} goAt {o.goAt}")); }
        if ((Round.Along(axis, road, dir, axis == Axis.NS ? s.ego.z : s.ego.x)) < -10f) { through = true; break; }
      }
      ran[kind]++; if (through) thr[kind]++; else locks++; tch[kind] += s.touches - t0; crs[kind] += s.crashes - c0; most = Mathf.Max(most, worst);
      if (!through && dbg) { foreach (var o in mine) Console.WriteLine(FormattableString.Invariant($"   its: kind {o.kind} {Round.Along(o.axis, o.road, o.dir, o.s):0.0} m before the middle, lane {o.lane} laneT {o.laneT:0.0} v {o.v:0.0} split {o.split:0.0} turn {o.turn} for {o.plannedFor} goAt {o.goAt} mergeWait {o.mergeWait} halfL {o.halfL:0.0}")); Near(s); }
      if (!through || s.touches > t0 || s.crashes > c0 || worst > 45f) Console.WriteLine($"MERGE case {c} kind {kind}: {(through ? "through" : "NOT through")} touches {s.touches - t0} {(s.touches > t0 ? s.lastTouchWhat : "")} crashes {s.crashes - c0} longest stand {worst:0} s; {why}");
    }
    if (bw != null) Console.WriteLine($"TREC {rows} rows of {Scene.N}+3 to {rec}");
    string[] name = { "ego comes over, cars", "ego comes over, motorcycles", "ego goes on, cars", "ego goes on, motorcycles" };
    for (int i = 0; i < 4; i++) Console.WriteLine($"MERGETEST {i} {ran[i]} {thr[i]} {tch[i]} {crs[i]} {kicked[i]} | {name[i]}: cases, through, touches, crashes, a motorcycle set off behind it as it moved over; longest stand {most:0} s");
  }

  // Roadworks or a parked van in the ego's lane and cars coming up behind in the other one: PASSTEST=<n>[,<first>] ./h.exe  (alone)
  // The ego 10 to 45 m short of it at 0 to 9 m/s, one or two cars 12 to 60 m behind at 5 to 13 m/s, some still in the ego's lane
  // and about to go round too, some still speeding up. Counted: a car the ego came in front of, by its own moving over, within the
  // last 2.5 s, that had to brake harder than 3 m/s2 (and than 4.5, the examiner's mark). Past it: within a minute.
  static void PassTest() {
    Traffic.WithBuses = false; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("PASSTEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 8700; bool dbg = Environment.GetEnvironmentVariable("TDBG") != null; string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet();
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0; // (for teaching)
    int past = 0, hard = 0, very = 0, tch = 0, crs = 0, dropped = 0; float took = 0f, worstAll = 0f;
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; foreach (var w in s.people.crossers) w.active = false;
      var rnd = new System.Random(c); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
      var b0 = s.traffic.blockers.First(); Axis axis; int road, k, dir, tries = 0;
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 500 && (Round.CrossOf(axis, road) >= 0 || s.traffic.everything.Any(o => o.still && o != b0 && o.axis == axis && o.road == road && Math.Abs(o.s - World.RoadPos(k)) < 100f)));
      float J = World.RoadPos(k), at = J + dir * R(48f, 58f), to = R(10f, 45f), v0 = Mathf.Min(R(0f, 9f), Mathf.Sqrt(4f * Mathf.Max(0f, to - 6f)));
      var cars = s.traffic.npcs.Where(o => o.kind == Npc.CAR && !o.still).Take(2).ToList();
      s.traffic.npcs.RemoveAll(o => !o.still); s.traffic.everything.RemoveAll(o => !o.still || o.still && o != b0 && s.traffic.blockers.Contains(o)); s.traffic.blockers.RemoveAll(o => o != b0);
      b0.axis = axis; b0.road = road; b0.dir = dir; b0.lane = 1; b0.s = at; b0.Place();
      for (float t = s.time; t < s.time + 120f; t += 0.5f) { bool ok = true; for (float u = 0f; u < 8f && ok; u += 0.5f) ok = new Route { axis = axis, road = road, dir = dir, lane = 1 }.LightAt(k, t + u) == OctoDrive.Light.Green; if (ok) { s.time = t; break; } }
      s.route = new Route { axis = axis, road = road, dir = dir, lane = 1 }; s.ClearDestination(); s.autoDest = false; s.egoTurns = false; s.plan.at = -1; s.plan.turn = 0;
      float es = at - dir * (to + b0.halfL + World.CAR_HALF_L); var p = s.route.Point(es); s.PlaceEgo(p.x, p.y, s.route.Heading(), v0);
      int m = 1 + rnd.Next(2); float behind = R(12f, 60f); var mine = new List<Npc>();
      for (int i = 0; i < m; i++) {
        var o = cars[i]; o.axis = axis; o.road = road; o.dir = dir; o.lane = rnd.Next(3) == 0 && behind > 25f ? 1 : 0; o.laneFrom = -1; o.laneT = 1f; o.turn = 0; o.turning = false; o.plannedFor = -1; o.goAt = -1; o.arriveT = -1f; o.courtesyAt = -1; o.waited = 0f; o.pull = 0f; o.split = 0f;
        o.v = Mathf.Min(rnd.Next(2) == 0 && behind > 25f ? R(4f, 8f) : R(5f, 13f), Mathf.Sqrt(6f * behind)); o.s = es - dir * (behind + World.CAR_HALF_L + o.halfL); o.Place(); s.traffic.npcs.Add(o); s.traffic.everything.Add(o); mine.Add(o); behind += o.halfL * 2f + o.v * R(1.2f, 3f);
      }
      int t0 = s.touches, c0 = s.crashes; float began = s.time; bool through = false, was = false, drop = false; var inP = new float[m]; var by = new bool[m]; var hist = new List<float>[m]; for (int i = 0; i < m; i++) hist[i] = new List<float>(); float worst = 0f; string why = "";
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      for (int f = 0; f < 60 * 60; f++) {
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++; }
        Go(s); float along = s.route.Along(s.ego.x, s.ego.z), acr = axis == Axis.NS ? s.ego.x : s.ego.z;
        if (was && !s.route.Changing && s.route.lane == 1) drop = true; was = s.route.Changing && s.route.lane == 0;
        for (int i = 0; i < m; i++) {
          var o = mine[i]; hist[i].Add(o.v); float fx = Mathf.Sin(o.heading), fz = Mathf.Cos(o.heading), dx = s.ego.x - o.x, dz = s.ego.z - o.z, ahead = dx * fx + dz * fz, side = Mathf.Abs(dx * fz - dz * fx), gap = ahead - o.halfL - World.CAR_HALF_L;
          float over = Mathf.Abs(s.ego.v * (axis == Axis.NS ? Mathf.Sin(s.ego.heading) : Mathf.Cos(s.ego.heading))); bool ip = ahead > 0f && ahead < 40f && side < 2.6f + (over > 0.5f ? 1f : 0f);
          if (ip && inP[i] <= 0f) by[i] = over > 0.3f; inP[i] = ip ? inP[i] + 1f / 60f : 0f; int h = hist[i].Count; float dec = h > 7 ? (hist[i][h - 7] - o.v) * 10f : 0f;
          if (ip && by[i] && inP[i] < 2.5f && gap < Mathf.Max(4f, 1.5f * o.v) && dec > worst) { worst = dec; why = FormattableString.Invariant($"at {s.time - began:0.0} s, {gap:0.0} m behind, v {o.v:0.0}, ego v {s.ego.v:0.0}"); }
        }
        if (dbg && f % 12 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - began:0.0} ego {(at - along) * dir:0.0} m before it, v {s.ego.v:0.0} lane {s.route.lane} changing {s.route.Changing} across {acr - World.RoadPos(road):0.0};") + string.Concat(mine.Select(o => FormattableString.Invariant($" car {(along - o.s) * dir:0.0} m back lane {o.lane} v {o.v:0.0} at {(axis == Axis.NS ? o.x : o.z) - World.RoadPos(road):0.0};"))));
        if ((along - at) * dir > b0.halfL + World.CAR_HALF_L + 1f) { through = true; took += s.time - began; break; }
      }
      if (through) past++; if (worst > 3f) hard++; if (worst > 4.5f) very++; if (drop) dropped++; tch += s.touches - t0; crs += s.crashes - c0; worstAll = Mathf.Max(worstAll, worst);
      if (!through || worst > 3f || s.touches > t0 || s.crashes > c0) Console.WriteLine(FormattableString.Invariant($"PASS case {c}: {(through ? "past" : "NOT past")}, made one brake at {worst:0.0} m/s2 {why}, change dropped {drop}, touches {s.touches - t0} crashes {s.crashes - c0}"));
    }
    if (bw != null) Console.WriteLine($"TREC {rows} rows of {Scene.N}+3 to {rec}");
    Console.WriteLine(FormattableString.Invariant($"PASSTEST {drv} {n} {past} {hard} {very} {tch} {crs} {dropped} {took:0.0} {worstAll:0.0} | cases, past, made one brake over 3, over 4.5 m/s2, touches, crashes, change dropped, seconds in all, hardest"));
  }

  // Part way into a lane change and stuck, standing at an angle, so that it backs off: ANGLETEST=<n>[,<first>] ./h.exe  (alone)
  // A parked van 4 to 10 m ahead in its own lane, a car standing 0.4 to 2 m ahead in the other for 14 s; 8 to 18 degrees askew.
  // Counted: backed, how far at most, its tail's side over the kerb (by how much), touches and crashes in 45 s.
  static void AngleTest() {
    Traffic.WithBuses = false; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("ANGLETEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 9400; bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    int backed = 0, tch = 0, crs = 0, kerb = 0, past = 0; float far = 0f, overMost = 0f;
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; foreach (var w in s.people.crossers) w.active = false;
      var rnd = new System.Random(c); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble(); var b0 = s.traffic.blockers.First(); Axis axis; int road, k, dir, tries = 0;
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 500 && (Round.CrossOf(axis, road) >= 0 || s.traffic.everything.Any(o => o.still && o != b0 && o.axis == axis && o.road == road && Math.Abs(o.s - World.RoadPos(k)) < 100f)));
      var car = s.traffic.npcs.First(o => o.kind == Npc.CAR && !o.still); s.traffic.npcs.RemoveAll(o => !o.still && o != car); s.traffic.everything.RemoveAll(o => !o.still && o != car || o.still && o != b0 && s.traffic.blockers.Contains(o)); s.traffic.blockers.RemoveAll(o => o != b0);
      float es = World.RoadPos(k) + dir * R(38f, 46f); s.route = new Route { axis = axis, road = road, dir = dir, lane = 1 }; s.ClearDestination(); s.autoDest = false; s.egoTurns = false; s.plan.at = -1; s.plan.turn = 0;
      float g0 = R(4f, 10f), g1 = R(0.4f, 2f), done = R(1.5f, 4f), skew = R(8f, 18f) * Mathf.Deg2Rad, len = R(8f, 12f);
      b0.axis = axis; b0.road = road; b0.dir = dir; b0.lane = 1; b0.s = es + dir * (World.CAR_HALF_L + b0.halfL + g0); b0.Place();
      s.route.laneFrom = 1; s.route.lane = 0; s.route.changeAt = es - dir * done; s.route.changeLen = len; float x0 = s.route.CentreAt(es);
      var toIn = new Route { axis = axis, road = road, dir = dir, lane = 0 }.LaneCentre() > new Route { axis = axis, road = road, dir = dir, lane = 1 }.LaneCentre() ? 1f : -1f;
      float hd = s.route.Heading(); float px = axis == Axis.NS ? x0 : es, pz = axis == Axis.NS ? es : x0;
      // Turned towards the inner lane, whichever side that is.
      float hp = hd + skew, sideways = axis == Axis.NS ? Mathf.Sin(hp) : Mathf.Cos(hp); if (Mathf.Sign(sideways) != toIn) hp = hd - skew;
      var keep = s.route; s.PlaceEgo(px, pz, hp, 0f); s.route = keep; float t0 = s.time, c0 = s.crashes, h0 = s.touches, back = 0f, over = 0f; bool rev = false, through = false; float tail0 = -1f;
      for (int f = 0; f < 60 * 45; f++) {
        if (s.time < t0 + 14f) { car.axis = axis; car.road = road; car.dir = dir; car.lane = 0; car.laneFrom = -1; car.laneT = 1f; car.turn = 0; car.turning = false; car.plannedFor = -1; car.split = 0f; car.pull = 0f; car.v = 0f; car.s = es + dir * (World.CAR_HALF_L + car.halfL + g1); car.Place(); }
        Go(s); float along = s.route.Along(s.ego.x, s.ego.z); if (s.lastCommand.reverse) rev = true; back = Mathf.Max(back, (es - along) * dir);
        float tx = s.ego.x - Mathf.Sin(s.ego.heading) * World.CAR_HALF_L, tz = s.ego.z - Mathf.Cos(s.ego.heading) * World.CAR_HALF_L, off = Mathf.Abs((axis == Axis.NS ? tx : tz) - World.RoadPos(road)) + World.CAR_HALF_W - World.HALF; if (tail0 < 0f) tail0 = off; over = Mathf.Max(over, off);
        if (dbg && f % 30 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.0} {(along - es) * dir:0.0} m on, v {s.ego.v:0.0} lane {s.route.lane} changing {s.route.Changing} askew {Mathf.DeltaAngle(s.route.Heading() * Mathf.Rad2Deg, s.ego.heading * Mathf.Rad2Deg):0} tail over the kerb {off:0.00}"));
        if ((along - b0.s) * dir > b0.halfL + World.CAR_HALF_L) { through = true; break; }
      }
      if (rev) backed++; if (through) past++; if (over > 0f) kerb++; far = Mathf.Max(far, back); overMost = Mathf.Max(overMost, over); tch += s.touches - (int)h0; crs += s.crashes - (int)c0;
      if (s.touches > h0 || s.crashes > c0 || over > 0f || !through) Console.WriteLine(FormattableString.Invariant($"ANGLE case {c}: back {back:0.0} m, over the kerb {over:0.00} m, touches {s.touches - h0} {(s.touches > h0 ? s.lastTouchWhat : "")} crashes {s.crashes - c0} past {through}"));
    }
    Console.WriteLine(FormattableString.Invariant($"ANGLETEST {n} {backed} {past} {kerb} {tch} {crs} {far:0.0} {overMost:0.00} | cases, backed, past the van, tail over the kerb, touches, crashes, furthest back, most over"));
  }

  // The ego in the junction, waiting to turn left, as its light goes red; one from the other way standing 0.5 to 5 m over its own
  // line, held there by that red; and a car waiting at the line on each side of the other road for the green it is about to
  // get. OVERGO=1: that car does not stay: by turns it sets off over its red at 2.2 m/s², looking at nothing, 0 to 1.5 s after the ego has
  // begun its turn, or its light goes green 0 to 3 s after the ego could first go. OVERLEFT=1: instead one comes up from 30 to 55 m away at 7 to 12 m/s,
  // signalling a left turn of its own, on a green that both have. OVERMAN=1 (with OVERGO): every car runs its red, and someone is on
  // the crossing the ego's turn ends over. OVERTEST=<n>[,<first>] ./h.exe  (alone)   Counted: how long until the ego is out, the others' standing, touches.
  static void OverTest() {
    Traffic.WithBuses = false; Walkers.WithAnimals = false; Traffic.WithEmergency = false; string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet();
    var q = Environment.GetEnvironmentVariable("OVERTEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 9600; bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    bool goes = Environment.GetEnvironmentVariable("OVERGO") != null, lefts = Environment.GetEnvironmentVariable("OVERLEFT") != null, foot = Environment.GetEnvironmentVariable("OVERMAN") != null; int met = 0, men = 0, manHit = 0, carHit = 0, carCrash = 0; float hardestHit = 0f, manNear = 99f;
    int ran = 0, slow = 0, never = 0, tch = 0, crs = 0; float sum = 0f, most = 0f;
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0; // (for teaching)
    var seen = Environment.GetEnvironmentVariable("OVERTOLD") != null ? new float[Scene.N] : null; int both = 0, autoOnly = 0, toldOnly = 0, neither = 0, bodyTold = 0, bodyNot = 0; // OVERTOLD=1: what the model is told, beside what the autopilot does
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; foreach (var w in s.people.crossers) w.active = false;
      bool Shut(Axis ax, int rd, float mid, float m) => s.traffic.everything.Any(b => b.still && b.axis == ax && b.road == rd && Math.Abs(b.s - mid) < m);
      var rnd = new System.Random(c); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble(); Axis axis, other; int road, k, dir, tries = 0;
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; other = axis == Axis.NS ? Axis.EW : Axis.NS; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 500 && (Round.On(axis, road, k) || Signals.SideRoad(axis, road, k, out _) || Signals.SideRoad(other, k, road, out _) || Shut(axis, road, World.RoadPos(k), 60f) || Shut(other, k, World.RoadPos(road), 60f)));
      float J = World.RoadPos(k), J2 = World.RoadPos(road); s.route = new Route { axis = axis, road = road, dir = dir, lane = 0 }; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var cars = s.traffic.npcs.Where(o => o.kind == Npc.CAR && !o.still).Take(3).ToList(); s.traffic.npcs.RemoveAll(o => !o.still && !cars.Contains(o)); s.traffic.everything.RemoveAll(o => !o.still && !cars.Contains(o));
      bool found = false; for (float t = s.time + 1f; t < s.time + 120f; t += 0.25f) if (s.route.LightAt(k, t) == OctoDrive.Light.Red && s.route.LightAt(k, t - 0.25f) != OctoDrive.Light.Red) { s.time = t - 1.5f; found = true; break; }
      bool runs = goes && (foot || c % 2 == 0), turnsGreen = goes && !runs; float wait0 = R(0f, 1.5f), wait1 = R(0f, 3f), goAt = -1f, gv = 0f, near = 99f;
      if (lefts) for (float t = s.time + 3f; t < s.time + 90f; t += 0.1f) if (s.route.LightAt(k, t) == OctoDrive.Light.Green) { s.time = t; break; }
      if (turnsGreen && found) for (float t = s.time + 3f; t < s.time + 90f; t += 0.1f) if (s.route.LightAt(k, t) == OctoDrive.Light.Green) { s.time = t - 1.5f - wait1; break; }
      if (!found) continue; ran++;
      void Put(Npc o, Axis ax, int rd, int dr, int lane, float at) { o.axis = ax; o.road = rd; o.dir = dr; o.lane = lane; o.laneFrom = -1; o.laneT = 1f; o.turn = 0; o.turning = false; o.plannedFor = -1; o.goAt = -1; o.arriveT = -1f; o.waited = 0f; o.pull = 0f; o.split = 0f; o.v = 0f; o.s = at; o.Place(); }
      float over = R(0.5f, 5f); Put(cars[0], axis, road, -dir, rnd.Next(2), J + dir * (World.STOP_DIST + cars[0].halfL - over)); if (lefts) { Put(cars[0], axis, road, -dir, 0, J + dir * R(30f, 55f)); cars[0].v = R(7f, 12f); cars[0].turn = -1; cars[0].plannedFor = k; } bool stands = Environment.GetEnvironmentVariable("OVERSTAND") != null; // (with OVERLEFT: it stands in its waiting place, and stays there)
      if (stands) { Put(cars[0], axis, road, -dir, 0, J + dir * (World.LEFT_WAIT + R(-0.1f, 0.6f))); cars[0].turn = -1; cars[0].plannedFor = k; } float runS = cars[0].s, leftV = cars[0].v, leftS = cars[0].s;
      for (int i = 1; i < 3; i++) { int dr = i == 1 ? 1 : -1; Put(cars[i], other, k, dr, rnd.Next(2), J2 - dr * (World.STOP_DIST + cars[i].halfL + R(0.3f, 1f))); }
      var at0 = s.route.Point(J - dir * World.LEFT_WAIT); s.PlaceEgo(at0.x, at0.y, s.route.Heading(), 0f); Autopilot.PlanTurn(s.plan, s.route, k, -1);
      float after = R(0f, 1f), walk = R(1f, 1.6f), part = R(0f, 0.6f), began = -1f; int way = rnd.Next(2) * 2 + 1; Walkers.Walker man = null; bool manTouched = false, carTouched = false;
      float t0 = s.time, outAt = -1f; int tc = s.touches, cc = s.crashes; s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      for (int f = 0; f < 60 * 50 && outAt < 0f; f++) {
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        if (bw != null && f % 12 == 0 && s.time >= t0 + 1.5f && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++; }
        float hx = s.ego.x, hz = s.ego.z, hh = s.ego.heading; int tw = s.touches; Go(s);
        if (seen != null && f % 6 == 0 && s.plan.active) { // is the model told of the one the autopilot gets out of the way of?
          Scene.Features(s, seen); bool told = seen[78] < 2f; if (Autopilot.AcrossBy != null) { if (told) both++; else { autoOnly++; var by = Autopilot.AcrossBy; Console.WriteLine(FormattableString.Invariant($"NOTTOLD case {c} t={s.time - t0:0.0} ego v {s.ego.v:0.0} asked {s.expertCommand.accel:0.0}; it: v {by.v:0.0} pace {by.pace:0.0} braking {by.braking} turning {by.turning} turn {by.turn}, {Mathf.Sqrt((by.x - s.ego.x) * (by.x - s.ego.x) + (by.z - s.ego.z) * (by.z - s.ego.z)):0.0} m off, heading off {Mathf.DeltaAngle(s.ego.heading * Mathf.Rad2Deg, by.heading * Mathf.Rad2Deg):0}")); } } else if (told) toldOnly++; else neither++;
          if (Autopilot.HeldBy != null) { if (seen[38] > 0.5f) bodyTold++; else bodyNot++; }
        }
        if (s.touches > tw) { if (s.lastTouchWhat == "a person") manTouched = true; else carTouched = true; }
        // (Both stand for the second and a half before the red: the ego has to have seen the other before it decides anything.)
        if (s.time < t0 + 1.5f) { s.plan.active = false; s.plan.go = false; cars[0].v = lefts ? leftV : 0f; if (lefts) { cars[0].s = leftS; cars[0].Place(); } s.ego.x = hx; s.ego.z = hz; s.ego.heading = hh; s.ego.v = 0f; }
        if (foot && s.plan.active && s.time >= t0 + 1.5f) {
          if (began < 0f) began = s.time;
          if (man == null && s.time >= began + after && Autopilot.ToExitCrossing(s.plan, s.ego.x, s.ego.z) > s.ego.v * s.ego.v / 5f + 2.5f) {
            men++; var nx = s.plan.next; float zp = s.plan.exitZp, r = World.RoadPos(nx.road), e = World.HALF + 1.2f;
            man = new Walkers.Walker { crosser = true, axis = nx.axis, road = nx.road, zp = zp, junction = road, speed = walk, wait = 999f, state = way, len = 2f * e };
            if (nx.axis == Axis.NS) { man.ax = r - e; man.az = zp; man.bx = r + e; man.bz = zp; } else { man.ax = zp; man.az = r - e; man.bx = zp; man.bz = r + e; }
            man.timer = part * man.len / walk; float g0 = way == 1 ? part : 1f - part; man.x = Mathf.Lerp(man.ax, man.bx, g0); man.z = Mathf.Lerp(man.az, man.bz, g0);
            s.people.all.Add(man); s.people.crossers.Add(man);
          }
        }
        if (man != null && man.active && man.OnCrossing) { // body to person
          float px = man.x - s.ego.x, pz = man.z - s.ego.z, sh = Mathf.Sin(s.ego.heading), ch = Mathf.Cos(s.ego.heading), f1 = Mathf.Max(0f, Mathf.Abs(px * sh + pz * ch) - World.CAR_HALF_L), s1 = Mathf.Max(0f, Mathf.Abs(px * ch - pz * sh) - World.CAR_HALF_W);
          manNear = Mathf.Min(manNear, Mathf.Sqrt(f1 * f1 + s1 * s1));
        }
        if (stands) { cars[0].s = leftS; cars[0].v = 0f; cars[0].turning = false; cars[0].axis = axis; cars[0].road = road; cars[0].dir = -dir; cars[0].lane = 0; cars[0].Place(); }
        if (runs) {
          if (goAt < 0f && s.plan.active && s.time >= t0 + 1.5f) goAt = s.time + wait0;
          if (goAt >= 0f && s.time >= goAt) gv = Mathf.Min(gv + 2.2f / 60f, 11f);
          cars[0].v = gv; runS -= dir * gv / 60f; cars[0].s = runS; cars[0].Place(); // (its brake lights stay on: the traffic is stopping it at its red)
        }
        if (s.time > t0 + 1.5f) for (float m = 0f; m < Mathf.Min(near, 3f); m += 0.1f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + m, World.CAR_HALF_W + m, cars[0].x, cars[0].z, cars[0].heading, cars[0].halfL, cars[0].halfW)) { near = m; break; }
        if (dbg && f % (goes ? 15 : 60) == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.0} ego ({s.ego.x - (axis == Axis.NS ? J2 : J):0.0},{s.ego.z - (axis == Axis.NS ? J : J2):0.0}) v {s.ego.v:0.0} yields {s.plan.yielding}; own light {s.route.LightAt(k, s.time)}; opposite v {cars[0].v:0.0}, cross {cars[1].v:0.0} {cars[2].v:0.0}"));
        float x = s.ego.x - (axis == Axis.NS ? J2 : J), z = s.ego.z - (axis == Axis.NS ? J : J2); if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) > World.HALF + World.CAR_HALF_L + 1f) outAt = s.time - t0;
      }
      if (outAt < 0f) { never++; outAt = 50f; } if (outAt > 12f) slow++; sum += outAt; most = Mathf.Max(most, outAt); tch += s.touches - tc; crs += s.crashes - cc;
      if (near < 3f) met++; if (manTouched) manHit++; if (carTouched) { carHit++; if (s.crashes > cc) { carCrash++; hardestHit = Mathf.Max(hardestHit, s.lastCrashSpeed); } }
      if (manTouched) Console.WriteLine($"OVERMAN case {c}: touched the person");
      if (outAt > 12f || s.touches > tc || s.crashes > cc || goes && near < 0.5f) Console.WriteLine(FormattableString.Invariant($"OVER case {c}{(runs ? " (it runs its red)" : turnsGreen ? " (its light goes green)" : "")}: other {over:0.0} m over its line, {near:0.0} m apart, last hit at {s.lastCrashSpeed:0.0} m/s, ego out after {outAt:0.0} s, touches {s.touches - tc} crashes {s.crashes - cc}, turning into its {(s.plan.next.lane == 0 ? "inner" : "OUTER")} lane"));
    }
    Console.WriteLine(FormattableString.Invariant($"OVERTEST {ran} {slow} {never} {tch} {crs} {sum:0.0} {most:0.0} {met} | cases, over 12 s in the junction, never out, touches, crashes, seconds in all, longest, came within 3 m of each other"));
    if (bw != null) Console.WriteLine($"TREC {rows} rows of {Scene.N}+3 to {rec}");
    if (seen != null) Console.WriteLine($"TOLD across: both {both}, autopilot only {autoOnly}, told only {toldOnly}, neither {neither}; someone by its body: told {bodyTold}, not {bodyNot}");
    if (foot) Console.WriteLine(FormattableString.Invariant($"OVERMAN {men} {manHit} {carHit} {carCrash} {hardestHit:0.0} {manNear:0.00} | someone put on the crossing, touched, the car touched, crashed, hardest m/s, least room to the person"));
  }

  // A car from the other way standing in its left turn, and the ego standing in the junction too: both may go again at the
  // same moment. OPPTEST=<n>[,<first>] ./h.exe   (alone)   Even cases: the ego turns left as well; odd: it goes straight on.
  // OPPBACK=1: with something behind the ego as it backs out of the other's way, by turns a car, a motorcycle (standing or
  // rolling up) and someone who steps in behind it at 1 to 2 m/s just as it starts to back.
  static void OppTest() {
    bool behind = Environment.GetEnvironmentVariable("OPPBACK") != null; int[] cases = new int[3], backed = new int[3], hit = new int[3]; float backMost = 0f;
    Traffic.WithBuses = false; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("OPPTEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 8500; bool dbg = Environment.GetEnvironmentVariable("TDBG") != null; string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet();
    var begin = typeof(Traffic).GetMethod("BeginTurn", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static);
    int allBacks = 0; int[] ran = new int[2], both = new int[2], touch = new int[2], crash = new int[2]; float least = 99f; int skipped = 0;
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; foreach (var w in s.people.crossers) w.active = false;
      bool Shut(Axis ax, int rd, float mid, float m) => s.traffic.everything.Any(b => b.still && b.axis == ax && b.road == rd && Math.Abs(b.s - mid) < m);
      var rnd = new System.Random(c); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble(); Axis axis, other; int road, k, dir, tries = 0;
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; other = axis == Axis.NS ? Axis.EW : Axis.NS; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 500 && (Round.On(axis, road, k) || Signals.SideRoad(axis, road, k, out _) || Signals.SideRoad(other, k, road, out _) || Shut(axis, road, World.RoadPos(k), 60f) || Shut(other, k, World.RoadPos(road), 60f)));
      int left = c % 2 == 0 ? 0 : 1; float J = World.RoadPos(k);
      s.route = new Route { axis = axis, road = road, dir = dir, lane = 0 }; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var car = s.traffic.npcs.First(o => o.kind == 0 && !o.still); var spare = new[] { s.traffic.npcs.FirstOrDefault(o => o.kind == 0 && !o.still && o != car), s.traffic.npcs.FirstOrDefault(o => o.Moto) }; s.traffic.npcs.RemoveAll(o => !o.still && o != car); s.traffic.everything.RemoveAll(o => !o.still && o != car);
      for (float t = s.time; t < s.time + 120f; t += 0.5f) { bool ok = true; for (float u = 0f; u < 8f && ok; u += 0.5f) ok = s.route.LightAt(k, t + u) == OctoDrive.Light.Green; if (ok) { s.time = t; break; } }
      car.axis = axis; car.road = road; car.dir = -dir; car.lane = 0; car.laneFrom = -1; car.laneT = 1f; car.plannedFor = k; car.turn = -1; car.goAt = -1; car.arriveT = -1f; car.waited = 0f; car.pull = 0f; car.s = J + dir * World.LEFT_WAIT; car.v = 0f; car.Place();
      begin.Invoke(begin.IsStatic ? null : s.traffic, new object[] { car });
      float room = 0f, d = 0f; // somewhere on its turn, the ego somewhere before the middle, half a hand to three metres between them
      for (int g = 0; g < 200; g++) {
        d = R(2.5f, 10f); float u = R(0f, 0.6f), iu = 1f - u; var pos = iu * iu * car.p0 + 2f * u * iu * car.pc + u * u * car.p2; var way = 2f * iu * (car.pc - car.p0) + 2f * u * (car.p2 - car.pc);
        var pe = s.route.Point(J - dir * d); room = -1f;
        for (float m = 0f; m < 4f; m += 0.05f) if (World.Overlap(pe.x, pe.y, s.route.Heading(), World.CAR_HALF_L + m, World.CAR_HALF_W + m, pos.x, pos.y, Mathf.Atan2(way.x, way.y), car.halfL, car.halfW)) { room = m; break; }
        if (room < 0.05f) { room = -1f; continue; }
        car.u = u; car.x = pos.x; car.z = pos.y; car.heading = Mathf.Atan2(way.x, way.y); car.s = axis == Axis.NS ? pos.y : pos.x; break;
      }
      if (room < 0f) { skipped++; continue; }
      var at = s.route.Point(J - dir * d); s.PlaceEgo(at.x, at.y, s.route.Heading(), 0f); Autopilot.PlanTurn(s.plan, s.route, k, left == 0 ? -1 : 0);
      int what = (c / 2) % 3; Npc tail = null; Walkers.Walker man = null; float egoS = s.route.Along(s.ego.x, s.ego.z), after = R(0f, 0.8f), revAt = -1f; bool rev = false, struck = false; float struckV = 0f, tailV = R(0f, 1f) < 0.5f ? 0f : R(1f, 4f);
      if (behind) {
        cases[what]++;
        if (what < 2) {
          tail = spare[what]; if (tail != null) {
          tail.axis = axis; tail.road = road; tail.dir = dir; tail.lane = 0; tail.laneFrom = -1; tail.laneT = 1f; tail.turn = 0; tail.turning = false; tail.plannedFor = k; tail.goAt = -1; tail.arriveT = -1f; tail.waited = 0f; tail.pull = 0f;
          tail.split = what == 1 && rnd.Next(2) == 0 ? 1f : 0f; tail.s = egoS - dir * (World.CAR_HALF_L + tail.halfL + R(1f, 5f) + (tailV > 0f ? 4f : 0f)); tail.v = tailV; tail.Place(); s.traffic.npcs.Add(tail); s.traffic.everything.Add(tail); }
        } else {
          float zp = egoS - dir * (World.CAR_HALF_L + R(0.6f, 3f)), side = rnd.Next(2) * 2 - 1, lc = s.route.LaneCentre(), from = lc + side * (World.CAR_HALF_W + R(0.8f, 3.5f)), end = lc - side * 6f;
          man = new Walkers.Walker { crosser = true, darter = true, axis = axis, road = road, zp = zp, junction = -1, speed = R(1f, 2f), wait = 999f, state = 1, len = Math.Abs(from - end), active = false };
          if (axis == Axis.NS) { man.ax = from; man.az = zp; man.bx = end; man.bz = zp; } else { man.ax = zp; man.az = from; man.bx = zp; man.bz = end; }
          man.x = man.ax; man.z = man.az; s.people.all.Add(man); s.people.crossers.Add(man);
        }
      }
      float hold = 1.5f + R(0f, 1.5f), t0 = s.time; int tc = s.touches, cc = s.crashes; bool carDone = false, egoDone = false; float near = 99f; car.v = 0f;
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      for (int f = 0; f < 60 * 40 && !(carDone && egoDone); f++) {
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        float hx = s.ego.x, hz = s.ego.z, hh = s.ego.heading; Go(s); if (s.time < t0 + hold) { s.ego.x = hx; s.ego.z = hz; s.ego.heading = hh; s.ego.v = 0f; }
        // (The first second and a half both stand: the ego has to have seen it before it decides anything.)
        if (s.time < t0 + 1.5f) { s.plan.active = false; s.plan.go = false; car.v = 0f; s.ego.x = hx; s.ego.z = hz; s.ego.heading = hh; s.ego.v = 0f; }
        if (s.lastCommand.reverse && !rev) { revAt = s.time; } if (s.lastCommand.reverse) rev = true; if (rev) backMost = Mathf.Max(backMost, -s.ego.v);
        if (man != null && !man.active && revAt >= 0f && s.time > revAt + after && !struck && man.state == 1) man.active = true;
        if (man != null && man.active && !struck && Mathf.Abs(s.ego.v) > 0.1f && World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L, World.CAR_HALF_W, man.x, man.z, 0f, Walkers.RADIUS, Walkers.RADIUS)) { struck = true; struckV = s.ego.v; }
        for (float m = 0f; m < 3f; m += 0.05f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + m, World.CAR_HALF_W + m, car.x, car.z, car.heading, car.halfL, car.halfW)) { near = Mathf.Min(near, m); break; }
        if (!car.turning) carDone = true; if (Mathf.Abs(s.ego.x - World.RoadPos(axis == Axis.NS ? road : k)) > 12f || Mathf.Abs(s.ego.z - World.RoadPos(axis == Axis.NS ? k : road)) > 12f) egoDone = true;
        if (dbg && f % 15 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.0} ego v {s.ego.v:0.0} asked {s.lastCommand.accel:0.0} active {s.plan.active} go {s.plan.go}; car u {car.u:0.00} v {car.v:0.0} turning {car.turning} held by us {car.heldByEgo}; rev {s.lastCommand.reverse} d {(J - s.route.Along(s.ego.x, s.ego.z)) * dir:0.0} turn {s.plan.turn}; near {near:0.00}"));
      }
      if (rev) allBacks++;
      if (behind) { if (rev) backed[what]++; if (struck || s.touches > tc || s.crashes > cc) { hit[what]++; Console.WriteLine(FormattableString.Invariant($"   BACK case {c} {(what == 0 ? "car" : what == 1 ? "motorcycle" : "person")} behind: {(struck ? $"touched the person at {struckV:0.0} m/s" : s.lastTouchWhat)}")); } }
      ran[left]++; if (carDone && egoDone) both[left]++; touch[left] += s.touches - tc; crash[left] += s.crashes - cc; least = Mathf.Min(least, near);
      if (!(carDone && egoDone) && dbg) { Environment.SetEnvironmentVariable("STOODWHY", "1"); Console.WriteLine($"   {WhyStands(s)}; back room {s.GetType().GetMethod("RoomBehind", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(s, new object[] { s.route.Along(s.ego.x, s.ego.z) })}"); Near(s); }
      if (!(carDone && egoDone) || s.touches > tc || s.crashes > cc) Console.WriteLine(FormattableString.Invariant($"OPP case {c} {(left == 0 ? "left" : "straight")}: ego {d:0.0} m before the middle, room {room:0.00}, held {hold:0.0} s; ego through {egoDone}, car through {carDone}, touches {s.touches - tc} {(s.touches > tc ? s.lastTouchWhat : "")} crashes {s.crashes - cc}"));
    }
    for (int i = 0; i < 2; i++) Console.WriteLine(FormattableString.Invariant($"OPPTEST {i} {ran[i]} {both[i]} {touch[i]} {crash[i]} {least:0.00} {skipped} | {(i == 0 ? "left" : "straight")}: cases, both through, touches, crashes, least room, not staged"));
    Console.WriteLine($"OPPBACKS {allBacks}");
    if (behind) for (int i = 0; i < 3; i++) Console.WriteLine(FormattableString.Invariant($"BACKTEST {i} {cases[i]} {backed[i]} {hit[i]} | {(i == 0 ? "car" : i == 1 ? "motorcycle" : "person")} behind: cases, backed, touched; fastest back {backMost:0.0} m/s"));
  }

  static bool AtLights(Npc n) {
    int k = 0; for (int i = 0; i < World.N_ROADS; i++) if (Math.Abs(World.RoadPos(i) - n.s) < Math.Abs(World.RoadPos(k) - n.s)) k = i;
    return (World.RoadPos(k) - n.s) * n.dir > 0f && (World.RoadPos(k) - n.s) * n.dir < 25f && !Signals.Unlit(n.axis == Axis.NS ? n.road : k, n.axis == Axis.NS ? k : n.road);
  }
  static string WhyStands(Simulation s) {
    var r = s.route; float al = r.Along(s.ego.x, s.ego.z); var st = r.NextStop(al, -3f); var I = System.Globalization.CultureInfo.InvariantCulture;
    string at = st.cross < 0 || st.dist > 30f ? "no line near" : string.Create(I, $"line {st.dist:0.0} m on, {(Signals.SideRoad(r.axis, r.road, st.cross, out _) ? "side road" : r.LightAt(st.cross, s.time).ToString())}");
    float sn = Mathf.Sin(s.ego.heading), cs = Mathf.Cos(s.ego.heading), best = 30f; string lead = "nothing ahead";
    foreach (var n in s.traffic.everything) { float ox = n.x - s.ego.x, oz = n.z - s.ego.z, ah = ox * sn + oz * cs, sd = ox * cs - oz * sn; if (ah < 0f || Mathf.Abs(sd) > 2.2f || ah - n.halfL - World.CAR_HALF_L > best) continue; best = ah - n.halfL - World.CAR_HALF_L; lead = string.Create(I, $"kind {n.kind} {best:0.0} m ahead, {sd:0.0} right, v {n.V:0.0}{(n.still ? " still" : "")}"); }
    string why = "";
    if (Environment.GetEnvironmentVariable("STOODWHY") != null) {
      float full = s.lastCommand.accel, noCars = Autopilot.Expert(s.ego, r, new List<Npc>(), s.time, s.people, s.plan).accel, noPeople = Autopilot.Expert(s.ego, r, s.traffic.everything, s.time, null, s.plan).accel;
      why = string.Create(I, $" | asks {full:0.0}, without cars {noCars:0.0}, without people {noPeople:0.0}, traffic held by {s.traffic.WhyHeld}");
    }
    return string.Create(I, $"ego ({s.ego.x:0.0},{s.ego.z:0.0}) {r.axis} r{r.road} d{r.dir} lane {r.lane}{(r.Changing ? " changing" : "")} turn {s.plan.turn} at {s.plan.at}{(s.plan.active ? " in it" : "")}{(s.plan.yielding ? " yielding" : "")} waited {s.plan.waited:0} | {at} | {lead}{why}");
  }
  static void BusTest() {
    Traffic.WithBuses = true;
    foreach (float trig in new[] { 30f, 22f, 16f, 12f, 10f, 9f, 8f, 7f, 6f, 4f, 2f })
      foreach (uint seed in Seeds3()) {
        var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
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
          Go(s);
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
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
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
          Go(s);
          float gap = (w.zp - s.route.Along(s.ego.x, s.ego.z)) * dir - World.CAR_HALF_L;
          if (!out_ && gap < trig) { w.state = 1; w.timer = 0f; out_ = true; vAt = s.ego.v; }
          if (out_ && w.active) minD = Math.Min(minD, Mathf.Sqrt((w.x - s.ego.x) * (w.x - s.ego.x) + (w.z - s.ego.z) * (w.z - s.ego.z)) - World.CAR_HALF_L);
        }
        Signals.GreenFor = null;
        if (!out_) Console.WriteLine($"   not out: ego at {(w.zp - s.route.Along(s.ego.x, s.ego.z)) * dir:0.0} m from it, v {s.ego.v:0.0}, stuck {s.stuckFor:0.0}");
        Console.WriteLine($"{(s.touches > 0 && s.crashes == c0 ? $"animal touch at {s.lastTouchSpeed:0.0}: " : "")}animal test {(kind == 1 ? "dog" : "cat")} trig {trig,4:0} m seed {seed,5}: ego v at it {vAt:0.0}, crashes {s.crashes - c0} {(s.crashes > c0 ? s.lastCrashWhat + " at " + s.lastCrashSpeed.ToString("0.0") : "")}, closest {minD:0.0} m, touches {s.touches} {s.lastTouchWhat}");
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
  // At 1.5 to 3 m/s, when the ego (kerb lane, 6 to 12 m/s) is 4 to 20 m away (DBYTIME=1: 1.2 to 3 s, which meets a slower car nearer). "No way": seen too late to stop short at 9 m/s2, 0.1 s after seeing it.
  static void DartTest() {
    Traffic.WithBuses = true; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("DARTTEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 9000;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet(); bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0;
    int hits = 0, noWay = 0, hitsNo = 0, ran = 0, tight = 0, hitsTight = 0; var at = new List<float>(); var rooms = new List<float>();
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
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
      float v0 = 6f + 6f * (float)rnd.NextDouble(), run = 1.5f + 1.5f * (float)rnd.NextDouble(), tt = 1.2f + 1.8f * (float)rnd.NextDouble(), far = 4f + 16f * (float)rnd.NextDouble(); bool byDist = Environment.GetEnvironmentVariable("DBYTIME") == null;
      s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var p = s.route.Point(zp - dir * 50f); s.PlaceEgo(p.x, p.y, s.route.Heading(), v0);
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      var man = new Walkers.Walker { crosser = true, darter = true, child = true, axis = axis, road = road, zp = zp, junction = -1, speed = run, wait = 999f, state = 1, len = 2f * edge, active = false };
      float r = World.RoadPos(road); if (axis == Axis.NS) { man.ax = r + side * edge; man.az = zp; man.bx = r - side * edge; man.bz = zp; } else { man.ax = zp; man.az = r + side * edge; man.bx = zp; man.bz = r - side * edge; }
      man.x = man.ax; man.z = man.az; s.people.all.Add(man); s.people.crossers.Add(man);
      float least = 99f, hitV = -1f, seenAt = -1f, seenV = 0f, seenD = 0f, t0 = 0f, hardest = 0f; bool put = false;
      for (int f = 0; f < 60 * 25; f++) {
        float left = (zp - s.route.Along(s.ego.x, s.ego.z)) * dir - s.egoHalfL;
        if (!put && (byDist ? left < far : left / Mathf.Max(1f, s.ego.v) < tt)) { put = true; man.active = true; man.timer = 0f; man.state = 1; t0 = s.time; }
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++; }
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        float vWas = s.ego.v; int tch = s.touches; Go(s);
        if (!put) continue;
        hardest = Mathf.Min(hardest, s.lastCommand.accel);
        if (seenAt < 0f && s.CanSee(man)) { seenAt = s.time - t0; seenV = s.ego.v; seenD = left - s.ego.v / 60f; } // (`left` is from before this step)
        float dx = man.x - s.ego.x, dz = man.z - s.ego.z, sn = Mathf.Sin(s.ego.heading), cs2 = Mathf.Cos(s.ego.heading), on = Mathf.Abs(dx * sn + dz * cs2) - s.egoHalfL, sd = Mathf.Abs(dx * cs2 - dz * sn) - World.CAR_HALF_W;
        float d = Mathf.Sqrt(Mathf.Max(0f, on) * Mathf.Max(0f, on) + Mathf.Max(0f, sd) * Mathf.Max(0f, sd)) - Walkers.RADIUS; least = Mathf.Min(least, d);
        if (dbg && (f % 6 == 0 || seenAt >= 0f && s.time - t0 < seenAt + 0.25f)) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.000} {left:0.00} m short, accel {s.ego.accel:0.0}, v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0}; child {Mathf.Abs((axis == Axis.NS ? man.x : man.z) - r):0.0} m from the middle, seen {s.CanSee(man)}, room {d:0.0}"));
        if (d <= 0.02f || s.touches > tch) { hitV = vWas; break; } // (the simulation's own contact too: it pushes the car back off what it hit, so the room never came to nothing)
        if (left < -s.egoHalfL * 2f - 1f || s.time > t0 + 12f || man.state != 1) break;
      }
      if (!put) continue; ran++;
      // What stopping takes from there: the brakes build up as in Ego.Update, to the 9 m/s2 the autopilot asks for.
      float need = 0f; for (float u = seenV, br = 0f; u > 0f; need += u / 60f) { br = Mathf.Min(9f, br + Ego.BRAKE_JERK / 60f); u -= br / 60f; }
      bool no = seenAt >= 0f && need > seenD - Walkers.RADIUS; if (no) noWay++; bool close = !no && need > seenD - Walkers.RADIUS - 0.5f; if (close) tight++;
      if (hitV > 0.3f) { hits++; if (no) hitsNo++; if (close) hitsTight++; at.Add(hitV); } else rooms.Add(least);
      if (hitV > 0.3f || least < 0.5f) Console.WriteLine(FormattableString.Invariant($"DART case {c}: v {v0:0.0} runs {run:0.0} from {(byDist ? $"{far:0.0} m" : $"{tt:0.0} s")} off; seen after {seenAt:0.0} s, {seenD:0.0} m off at {seenV:0.0} m/s(stopping takes {need + Walkers.RADIUS:0.0}){(no ? " (no way to stop)" : "")}: {(hitV > 0.3f ? $"hit at {hitV:0.0} m/s" : $"room {least:0.0} m")}, {s.time - t0 - seenAt:0.00} s after it showed; hardest braking {hardest:0.0}"));
    }
    Signals.GreenFor = null; rooms.Sort(); at.Sort();
    Console.WriteLine(FormattableString.Invariant($"DARTTEST {drv}: cases {ran} hit {hits} (no way to stop {hitsNo} of {noWay}, tight {hitsTight} of {tight}) | at {(at.Count > 0 ? at.Average() : 0f):0.0} m/s, most {(at.Count > 0 ? at[at.Count - 1] : 0f):0.0}; room least {(rooms.Count > 0 ? rooms[0] : 0f):0.0}, tenth {(rooms.Count > 0 ? rooms[rooms.Count / 10] : 0f):0.0} m"));
  }

  // The light turns yellow in front of the ego going straight on, 0.3 to 3.4 s from its line at its speed, with a car or a bus of the
  // traffic (driving itself) 1 to 2 s behind it where there is room for one:
  //   YELLOWTEST=<n>[,<first>] TDRV=auto|echo|weak|model [PNET=] [TREC=] [REDOFF=1: the autopilot before YellowLate] [RAIN=1] ./h.exe   (alone)
  // weak: the autopilot's answers, but for the first 1 to 2.4 s of yellow never more than 0.8 to 2 m/s2 of brake (what the model did).
  static void YellowTest() {
    Traffic.WithBuses = true; Walkers.WithAnimals = false; Traffic.WithEmergency = false;
    var q = Environment.GetEnvironmentVariable("YELLOWTEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 15000;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet(); bool dbg = Environment.GetEnvironmentVariable("TDBG") != null, rain = Environment.GetEnvironmentVariable("RAIN") != null;
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N];
    int reds = 0, stopped = 0, went = 0, over = 0, rear = 0, rearCrash = 0, tails = 0, hard = 0, neither = 0; float overMost = 0f, brakeMost = 0f, rearV = 0f;
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
      foreach (var w in s.people.crossers) w.active = false;
      s.SetSight(false, rain);
      var rnd = new System.Random(c); Axis axis; int road, k, dir, tries = 0; float R(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble();
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 500 && (Round.CrossOf(axis, road) >= 0 || Signals.Unlit(axis == Axis.NS ? road : k, axis == Axis.NS ? k : road) || s.traffic.everything.Any(b => b.still && b.axis == axis && b.road == road && Math.Abs(b.s - World.RoadPos(k)) < 90f)));
      float J = World.RoadPos(k), V = R(5f, 13.5f), lead = 0.7f, away = Mathf.Min(V * R(0.3f, 3.4f), 44f - V * lead), gapT = R(1f, 2f), weak = R(1f, 2.4f), least = R(0.8f, 2f); bool bus = c % 2 == 0;
      s.route = new Route { axis = axis, road = road, dir = dir, lane = rnd.Next(2) }; s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var tail = s.traffic.npcs.First(o => !o.still && (bus ? o.Bus : o.kind == 0)); s.traffic.npcs.RemoveAll(o => !o.still && o != tail); s.traffic.everything.RemoveAll(o => !o.still && o != tail);
      for (float t = s.time; t < s.time + 120f; t += 1f / 60f) if (s.route.LightAt(k, t) == OctoDrive.Light.Green && s.route.LightAt(k, t + 1f / 60f) == OctoDrive.Light.Yellow) { s.time = t - lead; break; }
      float start = J - dir * (World.STOP_DIST + World.CAR_HALF_L + away + V * lead); var p = s.route.Point(start); s.PlaceEgo(p.x, p.y, s.route.Heading(), V); Autopilot.PlanTurn(s.plan, s.route, k, 0);
      float back = V * gapT + World.CAR_HALF_L + tail.halfL; bool with = Math.Abs(J - start) + back < Math.Abs(World.RoadPos(1) - World.RoadPos(0)) - World.CAR_HALF_L; // (behind the last junction's line it would mind that one's light)
      if (with) { var o = tail; tails++; o.axis = axis; o.road = road; o.dir = dir; o.lane = s.route.lane; o.laneFrom = -1; o.laneT = 1f; o.turn = 0; o.turning = false; o.plannedFor = -1; o.goAt = -1; o.arriveT = -1f; o.waited = 0f; o.standT = 0f; o.split = 0f; o.pull = 0f; o.s = start - dir * back; o.v = V; o.Place(); }
      else { s.traffic.npcs.Remove(tail); s.traffic.everything.Remove(tail); }
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      int rr = s.redRuns, tc = s.touches, cc = s.crashes; float t0 = s.time, most = 0f, past = 0f, hitAt = 0f; bool crossed = false, stood = false;
      for (int f = 0; f < 60 * 9; f++) {
        if (drv != "auto" && (drv != "model" ? f % 3 == 0 : net.Due(s))) { var cmd = drv == "model" ? net.Drive(s) : s.expertCommand; if (drv == "weak" && s.time > t0 + lead && s.time < t0 + lead + weak) cmd.accel = Mathf.Max(cmd.accel, -least); s.modelCommand = cmd; s.modelStamp = s.time; }
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); }
        float vWas = s.ego.v, tailV = tail.v; int tw = s.touches; Go(s); float nose = (s.route.Along(s.ego.x, s.ego.z) - (J - dir * World.STOP_DIST)) * dir + World.CAR_HALF_L;
        most = Mathf.Max(most, -s.lastCommand.accel); if (s.touches > tw) hitAt = Mathf.Max(hitAt, Mathf.Abs(tailV - vWas));
        if (dbg && f % 6 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0 - lead:0.0} {s.route.LightAt(k, s.time)} nose {nose:0.0} v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0}{(with ? $"; behind {(s.route.Along(s.ego.x, s.ego.z) - tail.s) * dir - World.CAR_HALF_L - tail.halfL:0.0} v {tail.v:0.0}" : "")}"));
        if (s.ego.v < 0.1f && s.route.LightAt(k, s.time) == OctoDrive.Light.Red) { stood = true; past = Mathf.Max(past, nose); }
        if (nose > World.CAR_HALF_L * 2f) { crossed = true; break; }
      }
      bool red = s.redRuns > rr; if (red) reds++; if (crossed) went++; else if (stood) stopped++; else neither++; if (stood && past > 0f) { over++; overMost = Mathf.Max(overMost, past); }
      if (s.touches > tc) { rear++; rearV = Mathf.Max(rearV, hitAt); } if (s.crashes > cc) rearCrash++; if (most > 6.05f) hard++; brakeMost = Mathf.Max(brakeMost, most);
      if (red || s.touches > tc || stood && past > 0f || neither > 0 && !crossed && !stood) Console.WriteLine(FormattableString.Invariant($"YELLOW case {c}: {V:0.0} m/s, {away:0.0} m from the line at yellow, {(with ? $"{(bus ? "bus" : "car")} {gapT:0.0} s behind" : "nobody behind")}: {(red ? "over the line on red, " : "")}{(stood ? $"stood, nose {past:0.00} m past the line, " : crossed ? "went, " : "neither, ")}braked at most {most:0.0}, touches {s.touches - tc} crashes {s.crashes - cc} at {hitAt:0.0} m/s {s.lastTouchWhat}"));
    }
    Console.WriteLine(FormattableString.Invariant($"YELLOWTEST {drv} {n} {went} {stopped} {neither} {reds} {over} {overMost:0.00} {hard} {brakeMost:0.0} {tails} {rear} {rearCrash} {rearV:0.0} | cases, went, stopped, neither, over the line on red, stood past the line, by at most (m), braked over 6, hardest, someone behind, touched, crashed, at most (m/s)"));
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
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
      foreach (var w in s.people.crossers) w.active = false;
      var rnd = new System.Random(c); Axis axis; int road, k, dir, tries = 0;
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 500 && (Round.CrossOf(axis, road) >= 0 || s.traffic.everything.Any(b => b.still && b.axis == axis && b.road == road && Math.Abs(b.s - World.RoadPos(k)) < 90f)));
      float J = World.RoadPos(k), V = 5f + 8f * (float)rnd.NextDouble(), gapT = 1.1f + 1.1f * (float)rnd.NextDouble(), dec = 4f + 5f * (float)rnd.NextDouble();
      if (Environment.GetEnvironmentVariable("TWIDE") != null) { V = 3f + 11f * (float)rnd.NextDouble(); gapT = 0.7f + 0.4f * (float)rnd.NextDouble(); dec = 7f + 2f * (float)rnd.NextDouble(); } // closer and harder than any taught
      // LHARD=1: at 8 to 14 m/s, 0.5 to 0.8 s behind, and it brakes at 9 m/s2 after half a second: no time to settle.
      // LOUT=1: it does not brake: 1.2 to 2 s short of a car standing in the lane it moves over, and that one is there.
      bool hard = Environment.GetEnvironmentVariable("LHARD") != null, outs = Environment.GetEnvironmentVariable("LOUT") != null; float after = 2f, shows = 1.2f + 0.8f * (float)rnd.NextDouble();
      if (hard) { V = 8f + 6f * (float)rnd.NextDouble(); gapT = 0.5f + 0.3f * (float)rnd.NextDouble(); dec = 9f; after = 0.5f; }
      if (outs) { V = 8f + 5f * (float)rnd.NextDouble(); gapT = 0.9f + 0.6f * (float)rnd.NextDouble(); after = 99f; }
      s.route = new Route { axis = axis, road = road, dir = dir, lane = rnd.Next(2) }; s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var car = s.traffic.npcs.First(o => o.kind == 0 && !o.still); var stand = outs ? s.traffic.npcs.First(o => o.kind == 0 && !o.still && o != car) : null; s.traffic.npcs.RemoveAll(o => !o.still && o != car && o != stand); s.traffic.everything.RemoveAll(o => !o.still && o != car && o != stand);
      // Over the junction before the stretch and on: its light green for them.
      for (float t = s.time; t < s.time + 120f; t += 0.5f) { bool ok = true; for (float u = 0f; u < 8f && ok; u += 0.5f) ok = s.route.LightAt(k, t + u) == OctoDrive.Light.Green; if (ok) { s.time = t; break; } }
      float start = J - dir * 40f; var p = s.route.Point(start); s.PlaceEgo(p.x, p.y, s.route.Heading(), V); Autopilot.PlanTurn(s.plan, s.route, k, 0);
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      float carS = start + dir * (V * gapT + World.CAR_HALF_L + car.halfL + 1f), carV = V, least = 99f, hitV = -1f, over = -1f, standS = J + dir * (World.STOP_DIST + 40f); int lane = s.route.lane; float t0 = s.time;
      for (int f = 0; f < 60 * 14; f++) {
        if (outs && over < 0f && (standS - carS) * dir < carV * shows + car.halfL * 2f) over = s.time;
        if (s.time > t0 + after) carV = Mathf.Max(0f, carV - dec / 60f);
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        float vWas = s.ego.v, wasA = car.v; int tch = s.touches; carS += dir * carV / 60f;
        void Pin() { car.axis = axis; car.road = road; car.dir = dir; car.lane = lane; car.laneFrom = -1; car.laneT = 1f; car.turn = 0; car.turning = false; car.plannedFor = -1; car.s = carS; car.v = carV; car.split = 0f; car.pull = 0f; car.Place(); car.braking = s.time > t0 + after;
          if (over >= 0f) { car.lane = 1 - lane; car.laneFrom = s.time < over + 1.2f ? lane : -1; car.laneT = Mathf.Min(1f, (s.time - over) / 1.2f); car.Place(); }
          if (stand != null) { stand.axis = axis; stand.road = road; stand.dir = dir; stand.lane = lane; stand.laneFrom = -1; stand.laneT = 1f; stand.turn = 0; stand.turning = false; stand.plannedFor = -1; stand.s = standS; stand.v = 0f; stand.split = 0f; stand.pull = 0f; stand.Place(); stand.braking = true; } }
        Pin();
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) {
            Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++;
          }
        Go(s); Pin();
        float room = 99f; for (float g = 0f; g < 8f; g += 0.1f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + g, World.CAR_HALF_W, car.x, car.z, car.heading, car.halfL, car.halfW)) { room = g; break; }
        if (stand != null) { car.Place(); if (over >= 0f) Pin(); for (float g = 0f; g < room; g += 0.1f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + g, World.CAR_HALF_W, stand.x, stand.z, stand.heading, stand.halfL, stand.halfW)) { room = g; break; } }
        least = Mathf.Min(least, room);
        if (dbg && f % 12 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.0} ego v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0}; car v {carV:0.0}; room {room:0.0}"));
        if (room < 0.05f || s.touches > tch) { hitV = Mathf.Max(0f, vWas - (outs ? 0f : carV)); break; } // (the simulation's own contact too: it pushes the car back off what it hit, so the room never came to nothing)
        if ((carV <= 0f || over >= 0f && s.time > over + 1.5f) && s.ego.v < 0.1f) break;
      }
      if (hitV >= 0f) { hits++; at.Add(hitV); } else rooms.Add(least);
      if (hitV >= 0f || least < 0.5f) Console.WriteLine(FormattableString.Invariant($"LEAD case {c}: v {V:0.0} gap {gapT:0.00} s, it braked at {dec:0.0}: {(hitV >= 0f ? $"hit at {hitV:0.0} m/s" : $"room {least:0.0} m")}"));
    }
    rooms.Sort(); at.Sort();
    Console.WriteLine(FormattableString.Invariant($"LEADTEST {drv}: cases {n} hit {hits} | hit at {(at.Count > 0 ? at.Average() : 0f):0.0} m/s, most {(at.Count > 0 ? at[at.Count - 1] : 0f):0.0}; room least {(rooms.Count > 0 ? rooms[0] : 0f):0.0}, tenth {(rooms.Count > 0 ? rooms[rooms.Count / 10] : 0f):0.0}, median {(rooms.Count > 0 ? rooms[rooms.Count / 2] : 0f):0.0} m"));
  }

  // Two things found in the unseen drives of round 14 (11427, 11432, 11235), staged; alone, TREC=<file> for teaching:
  //   QUEUETEST=<n>[,<first>] TDRV=auto|echo|model ./h.exe   the ego turns (even cases right, odd left) and in the OTHER lane of the road
  //     it turns into a queue stands, its last car 0.5 to 9 m past the junction, for 8 to 16 s: a turn at full lock runs wide, half into it.
  //   TAILTEST=<n>[,<first>] TDRV=... ./h.exe   a long vehicle (an ambulance's or fire engine's size) turns right out of the kerb lane beside
  //     the ego, which goes straight on (even) or left (odd): its tail swings out over the ego's lane.
  static void BesideTest(bool tail) {
    Traffic.WithBuses = false; Walkers.WithAnimals = false; Traffic.WithEmergency = false; string name = tail ? "TAILTEST" : "QUEUETEST";
    var q = Environment.GetEnvironmentVariable(name).Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : tail ? 17000 : 16000;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet(); bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0;
    int ran = 0, hit = 0, never = 0, hard = 0; float took = 0f, most = 0f, worst = 0f;
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; foreach (var w in s.people.crossers) w.active = false;
      bool Shut(Axis ax, int rd, float mid, float m) => s.traffic.everything.Any(b => b.still && b.axis == ax && b.road == rd && Math.Abs(b.s - mid) < m);
      var rnd = new System.Random(c); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble(); Axis axis, other; int road, k, dir, tries = 0, side = tail ? (c % 2 == 0 ? 0 : -1) : c % 2 == 0 ? 1 : -1;
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; other = axis == Axis.NS ? Axis.EW : Axis.NS; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 500 && (Round.On(axis, road, k) || Signals.SideRoad(axis, road, k, out _) || Signals.SideRoad(other, k, road, out _) || Shut(axis, road, World.RoadPos(k), 60f) || Shut(other, k, World.RoadPos(road), 60f)));
      if (tries >= 500) continue; ran++;
      float J = World.RoadPos(k), J2 = World.RoadPos(road); s.route = new Route { axis = axis, road = road, dir = dir, lane = side > 0 ? 1 : 0 }; s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var cars = s.traffic.npcs.Where(o => o.kind == Npc.CAR && !o.still).Take(4).ToList(); s.traffic.npcs.RemoveAll(o => !o.still && !cars.Contains(o)); s.traffic.everything.RemoveAll(o => !o.still && !cars.Contains(o));
      void Put(Npc o, Axis ax, int rd, int dr, int lane, float at, float v) { o.axis = ax; o.road = rd; o.dir = dr; o.lane = lane; o.laneFrom = -1; o.laneT = 1f; o.turn = 0; o.turning = false; o.plannedFor = -1; o.goAt = -1; o.arriveT = -1f; o.waited = 0f; o.pull = 0f; o.split = 0f; o.v = v; o.s = at; o.Place(); }
      for (float t = s.time; t < s.time + 120f; t += 0.5f) { bool ok = true; for (float u = 0f; u < 9f && ok; u += 0.5f) ok = s.route.LightAt(k, t + u) == OctoDrive.Light.Green; if (ok) { s.time = t; break; } }
      float V = tail ? R(2f, 9f) : R(5f, 11f), start = J - dir * (tail ? R(24f, 34f) : 40f), stand = R(8f, 16f), back = R(-5f, 7f), itsV = R(3f, 7f);
      if (tail && c % 4 > 1) { V = R(0f, 2f); start = J - dir * (World.STOP_DIST + World.CAR_HALF_L + R(0f, 2f)); back = R(-14f, 0f); } // (half of them: off from the line together, as in 11235)
      var p = s.route.Point(start); s.PlaceEgo(p.x, p.y, s.route.Heading(), V); Autopilot.PlanTurn(s.plan, s.route, k, side);
      int nd = side == 0 ? 0 : s.plan.next.dir; float far = J2 + nd * World.HALF; var at = new float[4];
      if (tail) {
        cars[0].halfL = R(2.9f, 4.6f); cars[0].halfW = R(1.05f, 1.25f); Put(cars[0], axis, road, dir, 1, start + dir * back, itsV); cars[0].turn = 1; cars[0].plannedFor = k;
        for (int i = 1; i < 4; i++) Put(cars[i], other, 0, 1, 1, World.LO + 12f + 9f * i, 0f); // out of the way
      } else {
        float g = R(0.5f, 9f); for (int i = 0; i < 3; i++) { at[i] = far + nd * (g + cars[i].halfL); g += 2f * cars[i].halfL + R(1f, 3f); Put(cars[i], other, k, nd, side > 0 ? 0 : 1, at[i], 0f); }
        at[3] = far + nd * (R(8f, 25f) + cars[3].halfL); bool ahead = rnd.Next(3) == 0; if (ahead) Put(cars[3], other, k, nd, side > 0 ? 1 : 0, at[3], R(1f, 6f)); else Put(cars[3], other, 0, 1, 1, World.LO + 12f, 0f); // (now and then one going off ahead of it in its own lane)
      }
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto";
      float t0 = s.time, outAt = -1f, hitV = -1f, brake = 0f; int tc = s.touches, cc = s.crashes; bool turned = false;
      for (int f = 0; f < 60 * 45 && outAt < 0f && hitV < 0f; f++) {
        if (!tail && s.time < t0 + stand) for (int i = 0; i < 3; i++) { cars[i].s = at[i]; cars[i].v = 0f; cars[i].turning = false; cars[i].turn = 0; cars[i].plannedFor = -1; cars[i].Place(); }
        if (tail && !turned && !cars[0].turning) { cars[0].turn = 1; cars[0].plannedFor = k; } if (tail && cars[0].turning) turned = true;
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++; }
        float was = s.ego.v; Go(s); if (f > 30) brake = Mathf.Min(brake, s.lastCommand.accel);
        if (dbg && f % 12 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.0} ego ({s.ego.x - (axis == Axis.NS ? J2 : J):0.0},{s.ego.z - (axis == Axis.NS ? J : J2):0.0}) h {s.ego.heading * Mathf.Rad2Deg:0} v {s.ego.v:0.0} st {s.ego.steer:0.00} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0} turning {s.plan.active}; {(tail ? "the long one" : "the last")} ({cars[0].x - (axis == Axis.NS ? J2 : J):0.0},{cars[0].z - (axis == Axis.NS ? J : J2):0.0}) h {cars[0].heading * Mathf.Rad2Deg:0} v {cars[0].v:0.0}"));
        if (s.touches > tc || s.crashes > cc) { hitV = was; break; }
        float x = s.ego.x - (axis == Axis.NS ? J2 : J), z = s.ego.z - (axis == Axis.NS ? J : J2); if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) > World.HALF + 10f && (side == 0 ? ((axis == Axis.NS ? z : x) * dir > 0f) : !s.plan.active && s.route.axis == other)) outAt = s.time - t0;
      }
      if (hitV >= 0f) { hit++; worst = Mathf.Max(worst, hitV); Console.WriteLine(FormattableString.Invariant($"{name} case {c} {(side == 0 ? "straight" : side > 0 ? "right" : "left")}: hit {s.lastTouchWhat} at {hitV:0.0} m/s, {s.time - t0:0.0} s in")); }
      else if (outAt < 0f) { never++; Console.WriteLine(FormattableString.Invariant($"{name} case {c}: never out; at ({s.ego.x - (axis == Axis.NS ? J2 : J):0.0},{s.ego.z - (axis == Axis.NS ? J : J2):0.0}) v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0}")); }
      else { took += outAt; most = Mathf.Max(most, outAt); } if (brake < -5f) hard++;
    }
    Console.WriteLine(FormattableString.Invariant($"{name} {drv} {ran} {hit} {never} {hard} {took:0.0} {most:0.0} {worst:0.0} | cases, hit, never out in 45 s, braked over 5 m/s2, seconds in all, longest, hardest hit m/s"));
    if (bw != null) Console.WriteLine($"TREC {rows} rows of {Scene.N}+3 to {rec}");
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
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
        foreach (var w in s.people.crossers) w.active = false;
        var rnd = new System.Random(c); Axis axis, other; int road, k, dir, tries = 0;
        do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; other = axis == Axis.NS ? Axis.EW : Axis.NS; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
        while (tries++ < 500 && (Round.On(axis, road, k) || Signals.SideRoad(axis, road, k, out _) || Signals.SideRoad(other, k, road, out _) || Shut(axis, road, World.RoadPos(k), 75f) || Shut(other, k, World.RoadPos(road), 60f)));
        bool Shut(Axis ax, int rd, float mid, float m) { foreach (var b in s.traffic.everything) if (b.still && b.axis == ax && b.road == rd && Math.Abs(b.s - mid) < m) return true; return false; }
        float J = World.RoadPos(k), J2 = World.RoadPos(road), v0 = 5f + 7f * (float)rnd.NextDouble(), V = 6f + 8f * (float)rnd.NextDouble(), off = 1.8f * (float)rnd.NextDouble() - 0.9f; int d2 = rnd.Next(2) * 2 - 1, l2 = rnd.Next(2);
        if (Environment.GetEnvironmentVariable("TWIDE") != null) { v0 = 3f + 10f * (float)rnd.NextDouble(); V = rnd.Next(2) == 0 ? 3.5f + 2.5f * (float)rnd.NextDouble() : 14f + 5f * (float)rnd.NextDouble(); off = 3f * (float)rnd.NextDouble() - 1.5f; } // slower and faster than any taught
        // SWIDER=lesson: any speed and timing there is, but for a slice in the middle of them no lesson gets (kept out: 8 to 10 m/s and 0.2 to 0.8 s
        // late, and 15 to 16.5 m/s at any time); SWIDER=slice: only that slice, to measure how it does what it was never shown.
        if (Environment.GetEnvironmentVariable("SWIDER") is string wd) {
          bool Slice() => V > 8f && V < 10f && off > 0.2f && off < 0.8f || V > 15f && V < 16.5f;
          do { v0 = 3f + 10f * (float)rnd.NextDouble(); V = 3f + 16f * (float)rnd.NextDouble(); off = 3f * (float)rnd.NextDouble() - 1.5f; } while (Slice() != (wd == "slice"));
        }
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
          Go(s); Pin();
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

  // EDGETEST=<n>[,<first>] TDRV=auto|echo|model ./h.exe   (alone): the ego is let go from a side road (straight on, left, right by turns), and once its
  // nose is 0.3 to 6 m over the line a car or a motorcycle that was hidden is there on the main road, 1.5 to 5 s from the junction at 8 to 15 m/s,
  // from either side, and does not brake. Those where the ego could still stop short of the main road at 5 m/s2 are counted apart.
  // LOOKOFF=1: the autopilot that did not look again once over the line. TREC=<file>: for teaching.
  // NIGHT=1, RAIN=1: the weather. EDGEKIND=moto|car: only those. MOTOREACH=<m>: how far off a motorcycle is made out (0: as a car).
  // EDGEFAR=1: nothing hidden: it is on the main road from the start, 3 to 13 s from the junction, and the ego decides for itself when to go.
  static void EdgeTest() {
    Traffic.WithBuses = false; Walkers.WithAnimals = false; Traffic.WithEmergency = false; var q = Environment.GetEnvironmentVariable("EDGETEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 13000; bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet();
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0;
    var ran = new int[2]; var hit = new int[2]; var crash = new int[2]; var held = new int[2]; var close = new int[2]; int never = 0; var rooms = new[] { new List<float>(), new List<float>() };
    for (int c = first; c < first + n; c++) {
      uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; foreach (var w in s.people.crossers) w.active = false;
      bool Shut(Axis ax, int rd, float mid, float m) => s.traffic.everything.Any(b => b.still && b.axis == ax && b.road == rd && Math.Abs(b.s - mid) < m);
      var rnd = new System.Random(c); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble(); Axis axis, other; int road, k, dir, tries = 0;
      do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; other = axis == Axis.NS ? Axis.EW : Axis.NS; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
      while (tries++ < 2000 && (Round.On(axis, road, k) || !Signals.SideRoad(axis, road, k, out _) || Shut(axis, road, World.RoadPos(k), 45f) || Shut(other, k, World.RoadPos(road), 40f)));
      if (tries >= 2000) continue;
      float J = World.RoadPos(k), J2 = World.RoadPos(road), V = R(8f, 15f), T = R(1.5f, 5f), over = R(0.3f, 6f); int turn = c % 3 - 1, d2 = rnd.Next(2) * 2 - 1, l2 = rnd.Next(2); bool moto = rnd.Next(2) == 0, far = Environment.GetEnvironmentVariable("EDGEFAR") != null; if (Environment.GetEnvironmentVariable("EDGEKIND") is string ek) moto = ek == "moto";
      s.SetSight(Environment.GetEnvironmentVariable("NIGHT") != null, Environment.GetEnvironmentVariable("RAIN") != null); if (far) T = 3f + (T - 1.5f) / 3.5f * 10f;
      if (turn > 0) d2 = axis == Axis.NS ? -dir : dir; // (turning right it only has to do with those from the left)
      s.route = new Route { axis = axis, road = road, dir = dir, lane = turn > 0 ? 1 : 0 }; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
      var car = s.traffic.npcs.First(o => o.kind == (moto ? Npc.MOTO : Npc.CAR) && !o.still); s.traffic.npcs.RemoveAll(o => !o.still && o != car); s.traffic.everything.RemoveAll(o => !o.still && o != car);
      float carS = J2 - d2 * (far ? World.HALF + 2f + V * T : 400f), carV = far ? V : 0f; void Pin() { car.axis = other; car.road = k; car.dir = d2; car.lane = l2; car.laneFrom = -1; car.laneT = 1f; car.turn = 0; car.turning = false; car.plannedFor = -1; car.goAt = -1; car.s = carS; car.v = carV; car.split = 0f; car.pull = 0f; car.Place(); }
      Pin(); var p = s.route.Point(J - dir * (World.STOP_DIST + World.CAR_HALF_L + 12f)); s.PlaceEgo(p.x, p.y, s.route.Heading(), 3f); Autopilot.PlanTurn(s.plan, s.route, k, turn);
      s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto"; int tc = s.touches, cc = s.crashes, box = -1; float put = -1f, room = 9f, t0 = s.time, vPut = 0f, edgePut = 0f; bool stood = false, h = false, after = Environment.GetEnvironmentVariable("EDGEWAIT") != null; float through = -1f;
      for (int f = 0; f < 60 * 60; f++) {
        float nose = (s.route.Along(s.ego.x, s.ego.z) - J) * dir + World.STOP_DIST + World.CAR_HALF_L; // metres its nose is over the line (before it turns)
        if (put < 0f && Signals.EgoGoI >= 0 && nose >= over && !s.plan.active) { put = s.time; if (!far) carS = J2 - d2 * (World.HALF + car.halfL + V * T); carV = V; edgePut = World.STOP_DIST - World.HALF - nose; vPut = s.ego.v; box = vPut * vPut / 10f < edgePut - 0.3f - vPut * 0.25f ? 0 : 1; }
        if (put >= 0f || far) carS += d2 * carV / 60f; Pin();
        if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
        if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++; }
        Go(s); Pin(); if (put < 0f) continue;
        if (s.ego.v < 0.3f && (s.ego.x - (axis == Axis.NS ? J2 : J)) * (s.ego.x - (axis == Axis.NS ? J2 : J)) + (s.ego.z - (axis == Axis.NS ? J : J2)) * (s.ego.z - (axis == Axis.NS ? J : J2)) > 64f) stood = true;
        for (float m = 0f; m < room; m += 0.1f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + m, World.CAR_HALF_W + m, car.x, car.z, car.heading, car.halfL, car.halfW)) { room = m; break; }
        if (dbg && f % 12 == 0) Console.WriteLine(FormattableString.Invariant($"   t={s.time - put:0.0} nose {nose - World.STOP_DIST + World.HALF:0.0} m from the edge, v {s.ego.v:0.0} asked {s.expertCommand.accel:0.0} let go {Signals.EgoGoI >= 0}; it {(J2 - carS) * d2:0.0} m from the middle, seen {(Autopilot.View == null || Autopilot.View(car) != null)}, room {room:0.0}"));
        if (s.touches > tc || s.crashes > cc) { h = true; break; }
        if ((carS - J2) * d2 > 25f && !after) break;
        // EDGEWAIT=1: goes on until the ego is through as well, and says how long that took.
        if (after && (s.ego.x - (axis == Axis.NS ? J2 : J)) * (s.ego.x - (axis == Axis.NS ? J2 : J)) + (s.ego.z - (axis == Axis.NS ? J : J2)) * (s.ego.z - (axis == Axis.NS ? J : J2)) > 400f && s.time - put > 2f) { through = s.time - put; break; }
      }
      if (put < 0f) { never++; continue; }
      if (after && stood && !h) { if (through < 0f) Console.WriteLine($"EDGEWAIT case {c} not through"); else Console.WriteLine(FormattableString.Invariant($"EDGEWAIT through {through:0.0}")); }
      ran[box]++; if (h) hit[box]++; if (s.crashes > cc) crash[box]++; if (stood) held[box]++; if (!h && room < 1f) close[box]++; rooms[box].Add(h ? 0f : room);
      if (h || dbg || room < 1f) Console.WriteLine(FormattableString.Invariant($"EDGE case {c} {(turn < 0 ? "left" : turn > 0 ? "right" : "straight")}: {(moto ? "motorcycle" : "car")} {V:0.0} m/s, {T:0.0} s off, {(d2 * dir * (axis == Axis.NS ? 1 : -1) > 0 ? "one way" : "other way")} lane {l2}; ego {edgePut:0.0} m from the edge at {vPut:0.0} m/s ({(box == 0 ? "could stop" : "too late to stop")}): {(h ? "HIT" : $"room {room:0.0}")}{(stood ? ", waited" : "")}"));
    }
    for (int b = 0; b < 2; b++) Console.WriteLine(FormattableString.Invariant($"EDGETEST {(b == 0 ? "could_stop" : "too_late")} {ran[b]} {hit[b]} {crash[b]} {held[b]} {close[b]} {never} | cases, touched, crashed, waited for it at the edge, clean but within 1 m, (never let go)"));
    if (bw != null) Console.WriteLine($"TREC {rows} rows of {Scene.N}+3 to {rec}");
  }

  // CROSSTEST=<n>[,<first>] TDRV=auto|echo|model ./h.exe   (alone): the ego turns at its green, by turns right and left, and a car on the
  // road across runs its red into the turn (0.8 to 3.5 s from the middle when the turn begins, 7 to 13 m/s), or stops at its line as it should.
  // CROSSOFF=1: the autopilot as it was, that looked only at who comes the other way. TREC=<file>: for teaching.
  static void CrossTest() {
    Traffic.WithBuses = false; Walkers.WithAnimals = false; Traffic.WithEmergency = false; if (Environment.GetEnvironmentVariable("CROSSOFF") != null) Autopilot.CrossInTurn = false;
    var q = Environment.GetEnvironmentVariable("CROSSTEST").Split(','); int n = int.Parse(q[0]), first = q.Length > 1 ? int.Parse(q[1]) : 12000; bool dbg = Environment.GetEnvironmentVariable("TDBG") != null;
    string drv = Environment.GetEnvironmentVariable("TDRV") ?? "auto"; var net = drv == "model" ? LoadPlanner() : new PlannerNet();
    string rec = Environment.GetEnvironmentVariable("TREC"); using var bw = rec != null ? new System.IO.BinaryWriter(System.IO.File.Create(rec)) : null; var feats = new float[Scene.N]; int rows = 0;
    foreach (bool runs in new[] { true, false }) foreach (int side in new[] { 1, -1 }) {
      int ran = 0, hit = 0, crashed = 0, hard = 0, late = 0; float took = 0f, hitV = 0f;
      for (int c = first; c < first + n; c++) {
        uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; foreach (var w in s.people.crossers) w.active = false;
        bool Shut(Axis ax, int rd, float mid, float m) => s.traffic.everything.Any(b => b.still && b.axis == ax && b.road == rd && Math.Abs(b.s - mid) < m);
        var rnd = new System.Random(c); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble(); Axis axis, other; int road, k, dir, tries = 0;
        do { axis = rnd.Next(2) == 0 ? Axis.NS : Axis.EW; other = axis == Axis.NS ? Axis.EW : Axis.NS; road = rnd.Next(1, World.N_ROADS - 1); k = rnd.Next(1, World.N_ROADS - 1); dir = rnd.Next(2) * 2 - 1; }
        while (tries++ < 500 && (Round.On(axis, road, k) || Signals.SideRoad(axis, road, k, out _) || Signals.SideRoad(other, k, road, out _) || Shut(axis, road, World.RoadPos(k), 60f) || Shut(other, k, World.RoadPos(road), 60f)));
        float J = World.RoadPos(k), J2 = World.RoadPos(road), V = R(7f, 13f), T = R(0.8f, 3.5f), v0 = R(5f, 9f); int d2 = rnd.Next(2) * 2 - 1, l2 = rnd.Next(2);
        s.route = new Route { axis = axis, road = road, dir = dir, lane = side > 0 ? 1 : 0 }; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
        var car = s.traffic.npcs.First(o => o.kind == 0 && !o.still); s.traffic.npcs.RemoveAll(o => !o.still && o != car); s.traffic.everything.RemoveAll(o => !o.still && o != car);
        for (float t = s.time; t < s.time + 120f; t += 0.5f) { bool ok = true; for (float u = 0f; u < 9f && ok; u += 0.5f) ok = s.route.LightAt(k, t + u) == OctoDrive.Light.Green; if (ok) { s.time = t; break; } }
        var p = s.route.Point(J - dir * 40f); s.PlaceEgo(p.x, p.y, s.route.Heading(), v0); Autopilot.PlanTurn(s.plan, s.route, k, side);
        s.modelStops = s.modelSigns = s.modelRound = true; s.modelDrives = drv != "auto"; s.modelAlone = drv != "auto"; int tc = s.touches, cc = s.crashes; ran++;
        float carS = J2 - d2 * 400f, carV = 0f, t0 = s.time, began = -1f, hardest = 0f, outAt = -1f, hv = 0f, lineNose = J2 - d2 * (World.STOP_DIST + 1f);
        void Pin() { car.axis = other; car.road = k; car.dir = d2; car.lane = l2; car.laneFrom = -1; car.laneT = 1f; car.turn = 0; car.turning = false; car.plannedFor = -1; car.goAt = -1; car.s = carS; car.v = carV; car.split = 0f; car.pull = 0f; car.Place(); }
        for (int f = 0; f < 60 * 60 && outAt < 0f; f++) {
          if (began < 0f && s.plan.active) began = s.time;
          float to = began >= 0f ? 0f : ((s.plan.p0 - new Vector2(s.ego.x, s.ego.z)).magnitude) / Mathf.Max(3f, s.ego.v);
          if (began < 0f) { if (to < 3f) { carS = J2 - d2 * V * (T + to); carV = V; } }
          else { if (!runs) { float toLine = (lineNose - carS) * d2 - car.halfL; carV = Mathf.Min(carV, Mathf.Sqrt(6f * Mathf.Max(0f, toLine))); } carS += d2 * carV / 60f; }
          if (!runs) { float reach = lineNose - d2 * (car.halfL + V * V / 6f); if ((carS - reach) * d2 > 0f && began < 0f) carS = reach; } // (never where it could not stop any more)
          Pin();
          if (drv != "auto" && net.Due(s)) { s.modelCommand = drv == "model" ? net.Drive(s) : s.expertCommand; s.modelStamp = s.time; }
          if (bw != null && f % 12 == 0 && f > 0 && !s.expertCommand.reverse) { Scene.Features(s, feats); foreach (float y in feats) bw.Write(y); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(s.ExpertOnly() != null ? 3f : drv == "auto" ? 0f : 1f); rows++; }
          float was = s.ego.v; int tw = s.touches + s.crashes; Go(s); Pin();
          if (began >= 0f) hardest = Mathf.Min(hardest, s.lastCommand.accel); if (s.touches + s.crashes > tw) hv = Mathf.Max(hv, was);
          if (dbg && f % 12 == 0 && to < 1f) Console.WriteLine(FormattableString.Invariant($"   t={s.time - t0:0.0} ego ({(axis == Axis.NS ? s.ego.x - J2 : s.ego.x - J):0.0},{(axis == Axis.NS ? s.ego.z - J : s.ego.z - J2):0.0}) v {s.ego.v:0.0} asked {s.expertCommand.accel:0.0} by {Autopilot.AcrossBy != null}; car {(J2 - carS) * d2:0.0} m from the middle, v {carV:0.0}"));
          if (began >= 0f && !s.plan.active) outAt = s.time - began;
          if (s.touches > tc || s.crashes > cc) break;
        }
        bool h = s.touches > tc || s.crashes > cc; if (h) { hit++; hitV += hv; if (s.crashes > cc) crashed++; } else if (outAt < 0f) late++; else took += outAt; if (hardest < -2.5f) hard++;
        if (h || dbg) Console.WriteLine(FormattableString.Invariant($"CROSS case {(runs ? "runs" : "stops")} {(side > 0 ? "right" : "left")} {c}: car {V:0.0} m/s from the {(d2 * dir * (axis == Axis.NS ? 1 : -1) > 0 ? "left" : "right")}, {T:0.0} s off, lane {l2}, {(h ? $"hit, ego at {hv:0.0} m/s" : "clear")}"));
      }
      Console.WriteLine(FormattableString.Invariant($"CROSSTEST {drv} {(runs ? "runs" : "stops")} {(side > 0 ? "right" : "left")} {ran} {hit} {crashed} {hard} {late} {(hit > 0 ? hitV / hit : 0f):0.0} {took:0.0} | cases, touched, crashed, braked over 2.5, not out in time, ego's speed when touched, seconds in turns"));
    }
    if (bw != null) Console.WriteLine($"TREC {rows} rows of {Scene.N}+3 to {rec}");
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
    var seenT = Environment.GetEnvironmentVariable("OVERTOLD") != null ? new float[Scene.N] : null; int bodyTold = 0, bodyNot = 0;
    foreach (int side in new[] { -1, 1 }) {
      int through = 0, met = 0, touched = 0, crashed = 0, close = 0; var rooms = new List<float>(); var lates = new List<float>(); var hits = new List<float>(); float took = 0f;
      for (int c = first; c < first + each; c++) {
        uint seed = (uint)c; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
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
          Go(s);
          if (put && putAt < 0f) { putAt = s.time; v0 = vWas; }
          if (put && Autopilot.HeldBy != null) bodyT += 1f / 60f;
          if (seenT != null && f % 6 == 0 && s.plan.active && Autopilot.HeldBy != null) { Scene.Features(s, seenT); if (seenT[38] > 0.19f || seenT[47] > 0f) bodyTold++; else bodyNot++; }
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
            if (Environment.GetEnvironmentVariable("TNEAR") != null) foreach (var n in s.traffic.everything) if (Math.Abs(n.x - s.ego.x) < 18f && Math.Abs(n.z - s.ego.z) < 5f) Console.WriteLine(FormattableString.Invariant($"      beside: kind {n.kind} ({n.x:0.0},{n.z:0.00}) h {n.heading * Mathf.Rad2Deg:0} v {n.v:0.0} lane {n.lane} from {n.laneFrom} laneT {n.laneT:0.00} turn {n.turn}; ego ({s.ego.x:0.0},{s.ego.z:0.0})"));
          if (Environment.GetEnvironmentVariable("TDBG") != null && f == 0) foreach (var n in s.traffic.everything) { float on = ((s.route.axis == Axis.NS ? n.z : n.x) - s.route.Along(s.ego.x, s.ego.z)) * dir, off = Mathf.Abs((s.route.axis == Axis.NS ? n.x : n.z) - World.RoadPos(road)); if (on > 0f && on < 60f && off < World.HALF) Console.WriteLine(FormattableString.Invariant($"   on its road: kind {n.kind} still {n.still} {on:0.0} m ahead, dir {n.dir} lane {n.lane} at ({n.x:0.0},{n.z:0.0}) v {n.V:0.0}")); }
          if (Environment.GetEnvironmentVariable("TDBG") != null && s.plan.active && f % 12 == 0) {
            Console.WriteLine(FormattableString.Invariant($"   t={s.time:0.0} ego ({s.ego.x:0.0},{s.ego.z:0.0}) h {s.ego.heading * Mathf.Rad2Deg:0} v {s.ego.v:0.0} expert {s.expertCommand.accel:0.0} did {s.lastCommand.accel:0.0} touches {s.touches - t0} crashes {s.crashes - c0} man {(man == null ? "-" : $"({man.x:0.0},{man.z:0.0}) state {man.state} wait {man.carWait:0.0}")}"));
            if (man != null) { // how far off the path of its middle they are, and how far on
              float bd = 99f, on = 0f; for (float d = 0f; d < 15f; d += 0.25f) { Scene.Way(s, d, out float wx, out float wz, out _); float q0 = Mathf.Sqrt((wx - man.x) * (wx - man.x) + (wz - man.z) * (wz - man.z)); if (q0 < bd) { bd = q0; on = d; } }
              Console.WriteLine(FormattableString.Invariant($"      path: they are {bd:0.00} m off it, {on:0.0} m on; its end ({s.plan.p2.x:0.0},{s.plan.p2.y:0.0}); stopped {man.stopped}"));
            }
            foreach (var n in s.traffic.everything) if (Math.Abs(n.x - s.ego.x) < 5f + n.halfL * 1.6f && Math.Abs(n.z - s.ego.z) < 5f + n.halfL * 1.6f) Console.WriteLine(FormattableString.Invariant($"      near: kind {n.kind} ({n.x:0.0},{n.z:0.0}) h {n.heading * Mathf.Rad2Deg:0} v {n.v:0.0} still {n.still} turning {n.turning}"));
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
            if (Environment.GetEnvironmentVariable("TDBG") != null) { Environment.SetEnvironmentVariable("STOODWHY", "1"); Console.WriteLine("   " + WhyStands(s)); Near(s); }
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
    if (seenT != null) Console.WriteLine($"TOLD someone by its body: {bodyTold}, not told {bodyNot}");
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
          s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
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
          int c0 = s.crashes; float stood = 0f; bool past = false; var held = new Dictionary<string, int>();
          for (int k = 0; k < 60 * 60 && !past; k++) {
            Go(s);
            float d = (J - s.route.Along(s.ego.x, s.ego.z)) * dir;
            // What it stood for, by the second: a car on the main road crawling (under 2 m/s) or standing; one coming; the road unseen;
            // one in the junction or opposite; people; the queue before it.
            if (k % 60 == 0 && d < 30f && d > World.HALF && s.ego.v < 0.3f) {
              string w = s.traffic.WhyHeld ?? ""; int vi = w.IndexOf(" v "); float hv = vi > 0 && float.TryParse(w.Substring(vi + 3).Split(' ')[0], out float pv) ? pv : -1f; bool main = w.StartsWith(u.major.ToString() + " ");
              float toL = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z), -3f).dist;
              string b = toL > 4f ? "queue before it" : Autopilot.ZebraStop(minor, road, dir, s.route.Along(s.ego.x, s.ego.z), s.people, World.CAR_HALF_L, true) < 6f ? "people" : w.StartsWith("unseen") ? "main road unseen" : vi < 0 ? "other" : main ? (hv < 2f ? "main road car crawling or standing" : "main road car coming") : "one opposite";
              held[b] = held.TryGetValue(b, out int hb) ? hb + 1 : 1; }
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
          if (!past || s.crashes > c0 || s.durRuns > 0) Console.WriteLine($"   (DUR runs {s.durRuns})"); if (!past || s.crashes > c0 || s.durRuns > 0 || s.priorityRuns > 0) Console.WriteLine($"   DUR case ({u.i},{u.j}) dir {dir} seed {seed}: through {past}, crashes {s.crashes - c0}, stood {stood:0.0} s, prio {s.priorityRuns}, hit {s.lastCrashWhat} at {s.lastCrashSpeed:0.0} m/s; stood for: {string.Join(", ", held.OrderByDescending(h => h.Value).Select(h => $"{h.Key} {h.Value} s"))}");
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
              s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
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
                Go(s);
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
  // (Written by Unity: -executeMethod OctoDrive.EditorTools.Capture.ExportCity, to be run again after any change to what stands in the city. The one
  // of 21 Dec was used up to 4e8ff63: 217 parked cars where the game has 366, houses where it has car parks. keepoff: the car parks, which people keep off.)
  static List<Rect> city, keepOff;
  static List<Rect> KeepOff => keepOff ??= Rects("keepoff");
  static List<Rect> Rects(string file) => System.IO.File.ReadAllLines($"D:/OctoCode/tools/headless/city_{file}.txt").Select(line => { var f = line.Split(' '); var inv = System.Globalization.CultureInfo.InvariantCulture;
    return new Rect(float.Parse(f[0], inv), float.Parse(f[1], inv), float.Parse(f[2], inv), float.Parse(f[3], inv)); }).ToList();
  // Lessons and long drives: of every four seeds two by day, one in rain, one at night, as in the game. (It was one in night and rain at once, which
  // the game does not have; no lesson and no long drive had either of the game's two.) The game also has half the people out then; here all of them are.
  static void SeedSight(Simulation s, uint seed) => s.SetSight(seed % 4 == 3, seed % 4 == 2);
  static void City(Simulation s) {
    Simulation.DriveOnPerception = Environment.GetEnvironmentVariable("TRUTH") == null;
    if (Environment.GetEnvironmentVariable("NOOBST") != null) return;
    if (city == null) {
      string now = BitConverter.ToString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(System.IO.File.ReadAllText("D:/OctoCode/unity/Assets/OctoDrive/Scripts/CityBuilder.cs").Replace("\r", "")))).Replace("-", "").ToLowerInvariant();
      if (now != System.IO.File.ReadAllText("D:/OctoCode/tools/headless/city_source.txt").Trim()) { Console.WriteLine("RED: CityBuilder.cs is not the one the city was exported from: run OctoDrive.EditorTools.Capture.ExportCity in Unity (OLDCITY=1 to go on all the same)"); if (Environment.GetEnvironmentVariable("OLDCITY") == null) Environment.Exit(3); }
      city = Rects("obstacles");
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
              s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
              if (Environment.GetEnvironmentVariable("NIGHT") != null || Environment.GetEnvironmentVariable("RAIN") != null) s.SetSight(Environment.GetEnvironmentVariable("NIGHT") != null, Environment.GetEnvironmentVariable("RAIN") != null);
              for (int w = 0; w < 60 * 30; w++) Go(s); // the traffic settled in
              int road = axis == Axis.NS ? Round.I : Round.J, cross = Round.CrossOf(axis, road);
              float J = World.RoadPos(cross);
              s.route = new Route { axis = axis, road = road, dir = dir, lane = lane };
              s.ClearDestination(); s.autoDest = false; s.egoTurns = false; s.ClearDrive();
              foreach (var n in s.traffic.npcs) if (!n.still && n.axis == axis && n.road == road && n.dir == dir && Math.Abs(n.s - (J - dir * 55f)) < 12f) { n.s -= 30f * dir; n.Place(); }
              var p = s.route.Point(J - dir * 55f); s.PlaceEgo(p.x, p.y, s.route.Heading(), 5f);
              Autopilot.PlanTurn(s.plan, s.route, cross, turn);
              int c0 = s.crashes, t0 = s.touches, r0 = s.redRuns; float stood = 0f; bool past = false; var seen = new HashSet<long>(); int ov = 0; int rr0 = s.roundRuns;
              for (int k = 0; k < 60 * 90 && !past; k++) {
                Go(s);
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
          s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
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
          if (em != null && (k % (Mathf.Abs(s.ego.v) < PlannerNet.WALK ? Math.Max(examEvery, 12) : examEvery) == 0 || turnBegins)) { var x = s.expertCommand;
            s.modelCommand = em == "planner" ? (planner ??= LoadPlanner()).Drive(s) : em == "echo" ? x : em == "nobrake" ? new Command { steer = x.steer, accel = Mathf.Max(x.accel, 1f) } : em == "nopeople" ? Autopilot.Expert(s.ego, s.route, s.traffic.everything, s.time, null, s.plan) : default; if (guardLook == 0 || k % guardLook == 0 || turnBegins) s.modelStamp = s.time; }
          int hadFaults = exam.faults.Count;
          Go(s); k++;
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
      if (exam.cutsAway > 0) Console.WriteLine($"AWAY form {form}: {exam.cutsAway} braked hard for the ego moving out of their way (not marked; a fail if it were)");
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
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.people.AddBusRiders(s.traffic.busStops);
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
        Go(s); k++;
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
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
        s.StartSomewhere(); s.autoDest = true;
        for (int k = 0; k < 300; k++) Go(s);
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
          Go(s);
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
      s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
      s.StartSomewhere(); SeedSight(s, seed);
      s.autoDest = seed % 2 == 0; if (!s.autoDest) s.ClearDestination();
      for (int k = 0; k < 300; k++) Go(s);
      float wasX = 0f, wasZ = 0f; int downs = 0, downAt = 0; var hits = new Hits(); int overruns = 0; bool wasOver = false; float lastChange = -99f; var jolts = new Jolts();
      s.modelDrives = drive; int seen = 0, touchSeen = s.touches, crashSeen = s.crashes, c0 = s.crashes, red0 = s.redRuns, dur0 = s.durRuns, pri0 = s.priorityRuns, tch0 = s.touches, rr0 = s.roundRuns, ev0 = s.evNoYield; float idle = 0f, odo = 0f, overT = 0f, wrongT = 0f, toldFor = 0f; bool faulted = false;
      // PALONE=1: no safety driver at all, not even where a model is not taught yet (sirens, DUR, YOL VER, the roundabout).
      s.modelAlone = drive && Environment.GetEnvironmentVariable("PALONE") != null;
      // PEVERY: steps between the model's answers (12 = five a second, as the camera model; this one is cheap
      // enough to answer every step). Rows are written five times a second either way.
      // And at once when its turn begins (PLATE=1: not).
      int every = int.Parse(Environment.GetEnvironmentVariable("PEVERY") ?? "3"); bool wasTurn = false, wasTold = false; float lastTurn = -99f;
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
        if (drive && (k % every == 0 && Mathf.Abs(s.ego.v) >= PlannerNet.WALK || turnBegins) && k % 12 != 0) { Scene.Features(s, f); s.modelCommand = Answer(s, f); s.modelStamp = s.time; }
        // Rolling to a stand it is under 1 m/s for a fifth of a second: one row or none. What a model makes of 0.3 m/s at a crossing it had
        // never been shown, and it went back and forth between gas and brake there. So there a row every twentieth of a second.
        if (bw != null && k % 3 == 0 && k % 12 != 0 && s.ego.v > 0.03f && s.ego.v < 1f && s.expertCommand.accel < -0.5f && !s.expertCommand.reverse && s.ExpertOnly() == null) {
          Scene.Features(s, f); foreach (float x in f) bw.Write(x); bw.Write(s.expertCommand.steer); bw.Write(s.expertCommand.accel); bw.Write(drive ? (s.ModelHasIt ? 1f : 2f) : 0f); rows++; slowRows++;
        }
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
        // PEMPTY=1: the counter's own test: every 20 s, where nothing in the inputs asks for it, 0.4 s of hard braking. It must count each.
        if (emptyTest && drive) {
          if (k > emptyPutAt + 24 && k - emptyPutAt > 1200 && s.ego.v > 5f && s.guardT <= 0f && s.time - emptyWhyAt > 1f) { emptyPutAt = k; emptyPut++; }
          if (k - emptyPutAt < 24) { s.modelCommand = new Command { steer = s.modelCommand.steer, accel = -6f }; s.modelStamp = s.time; }
        }
        Go(s); NoteLine(s, !drive || s.guardT <= 0f); NoteEmpty(s, !drive || s.guardT <= 0f); NoteHelp(s);
        // Every turn, and those with someone on the crossing it ends over (the car moving): how much over the pace of
        // 2 m/s there, how near to them, and whether anything was touched (TURNS at the end).
        if (inTurn) {
          lastTurn = s.time;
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
        hits.Step(s);
        // OVERRUN: out of its lane at speed, whoever drives: over 5 m/s, no turn now nor in the last 3 s, the car's middle over 0.8 m off its lane's (while
        // changing lanes and for 3 s after: over 0.8 m outside the outermost of the two), once each time. Only counted; the safety driver's rule also looks 0.7 s ahead.
        {
          var rt = s.route; if (rt.Changing) lastChange = s.time;
          float at0 = rt.Across(s.ego.x, s.ego.z), l0 = LaneMid(rt, 0), l1 = LaneMid(rt, 1);
          bool two = s.time - lastChange < 3f && s.time >= lastChange, turned = s.plan.active || s.time >= lastTurn && s.time - lastTurn < 3f;
          bool over = !turned && s.ego.v > 5f && !s.plan.round && (two ? at0 < Mathf.Min(l0, l1) - 0.8f || at0 > Mathf.Max(l0, l1) + 0.8f : Mathf.Abs(at0 - rt.CentreAt(rt.Along(s.ego.x, s.ego.z))) > 0.8f);
          if (over && !wasOver) { overruns++; if (Environment.GetEnvironmentVariable("LANEWHY") != null) Console.WriteLine(FormattableString.Invariant($"OVERRUN {seed} {s.time:0.0} v {s.ego.v:0.0} after a change {two} lane {rt.lane} at ({s.ego.x:0},{s.ego.z:0})")); }
          wasOver = over;
        }
        if (s.touches > touchSeen) { touchSeen = s.touches; if (!first) Console.WriteLine(FormattableString.Invariant($"TOUCHED {seed} t={s.time:0} {(s.ModelHasIt ? "the model had the car" : "the safety driver had it")}, {hits.Who(s)}")); }
        if (first) {
          idle = s.ego.v < 0.3f && s.expertCommand.accel > 0.5f ? idle + 1f / 60f : 0f;
          // (Not what the start itself did: put down at a side road's mouth, a car "pulled out" 13 m and 2 s into its drive.)
          if (clock < 3f) { red0 = s.redRuns; dur0 = s.durRuns; pri0 = s.priorityRuns; rr0 = s.roundRuns; }
          if (Mathf.Abs(s.ego.x - wasX) + Mathf.Abs(s.ego.z - wasZ) > 5f && k > 0) { downs++; downAt = k; } { int jn = jolts.n; jolts.Note(s.ego.v, s.time, downAt == k); if (JWHY) { if (k % 12 == 0) { jw.Add(FormattableString.Invariant($"{s.ego.v:0.0}/{s.lastCommand.accel:0.0}{(s.plan.active ? "t" : "")}{(s.route.Changing ? "c" : "")}")); if (jw.Count > 25) jw.RemoveAt(0); } if (jolts.n > jn) { var st = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z)); Console.WriteLine(FormattableString.Invariant($"JOLT {seed} t={s.time:0.0} line {st.dist:0} light {(st.cross >= 0 ? s.route.LightAt(st.cross, s.time).ToString() : "-")} turn {s.plan.turn} lead {(s.leadCar != null ? $"{(s.leadCar.x - s.ego.x) * Mathf.Sin(s.ego.heading) + (s.leadCar.z - s.ego.z) * Mathf.Cos(s.ego.heading):0} m v {s.leadCar.v:0.0}" : "none")} | v/asked every 0.2 s: {string.Join(" ", jw)}")); } } } wasX = s.ego.x; wasZ = s.ego.z; // put down somewhere else (past the end of a road out of the city)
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
            // (A vehicle that drives into the car by its own way is never a "crash" in the simulation, whatever its speed: until build 118 this line was not here and no long drive alone told of one.)
            : s.touches > tch0 && s.lastTouchWhat != null ? hits.Who(s)
            : idle > 20f ? "stood 20 s with the way clear" : null;
          tch0 = s.touches;
          if (Environment.GetEnvironmentVariable("PWHERE") is string pw && s.time > float.Parse(pw) - 1.2f) { float al = s.route.Along(s.ego.x, s.ego.z); var st = s.route.NextStop(al, -2f); Console.WriteLine(FormattableString.Invariant($"   where t={s.time:0.00} {s.route.axis} road {s.route.road} dir {s.route.dir} lane {s.route.lane} along {al:0.0} xz {s.ego.x:0.0},{s.ego.z:0.0} v {s.ego.v:0.0} next stop {st.cross} in {st.dist:0.0} light {(st.cross >= 0 ? s.route.LightAt(st.cross, s.time).ToString() : "-")} plan at {s.plan.at} turn {s.plan.turn} active {s.plan.active} red {s.redRuns}")); }
          if (fault != null) { Console.WriteLine($"OVERRUNS {seed} {overruns}"); Console.WriteLine($"JOLTS {seed} {jolts.n} walking {jolts.slow}"); Console.WriteLine($"GAVEUP {seed} planned {s.turnsPlanned} arrived {s.arrivals}: {string.Join("; ", s.turnsGivenUp.Select(q => $"{q.Value} {q.Key}"))}"); Console.WriteLine(FormattableString.Invariant($"PUTDOWN {seed} {downs} times, the last {(downs > 0 ? $"{(k - downAt) / 60f:0.0} s before the end" : "never")}")); Console.WriteLine(FormattableString.Invariant($"FIRST {seed} {(drive ? s.modelKm * 1000 : odo):0} {k / 60f:0} {(s.ExpertOnly() != null ? "untaught" : "taught")} {fault}")); firsts.Add(drive ? s.modelKm * 1000 : odo); faulted = true; break; }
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
          // LANEWHY=1: where the car left its lane: off the middle (towards the kerb is more than 0), its nose's direction, the shift the autopilot keeps from parked cars there, seconds since a turn.
          if (Environment.GetEnvironmentVariable("LANEWHY") != null) {
            var rr = s.route; float ss = rr.Along(s.ego.x, s.ego.z); var kp = rr.Point(ss, -1f); float kerbSide = Mathf.Sign(rr.Across(kp.x, kp.y) - rr.CentreAt(ss));
            float toKerb = (rr.Across(s.ego.x, s.ego.z) - rr.CentreAt(ss)) * kerbSide, skew = Mathf.Sin(s.ego.heading - rr.Heading()) * Mathf.Rad2Deg;
            Console.WriteLine(FormattableString.Invariant($"LANEWHY {seed} {s.time:0.0} {s.guardWhy.Replace(' ', '_')} off {toKerb:0.00} skew {skew:0.0} shift {s.Caution(rr, ss).shift:0.00} lane {rr.lane} v {s.ego.v:0.0} since_turn {s.time - lastTurn:0.0} at ({s.ego.x:0},{s.ego.z:0}) {rr.axis}"));
          }
          if (Environment.GetEnvironmentVariable("PDBG") != null) Console.WriteLine($"   {seed} t={s.time:0.0} {s.guardWhy}: v {s.ego.v:0.0} turning {s.plan.active} turn {s.plan.turn} changing {s.route.Changing} expert a {s.expertCommand.accel:0.0} st {s.expertCommand.steer:0.00} model a {s.modelCommand.accel:0.0} st {s.modelCommand.steer:0.00} | {string.Join(", ", new[] { 5, 9, 10, 12, 13, 14, 15, 16, 17, 20, 21, 22, 23, 24, 25, 26, 33, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68 }.Where(i => i == 5 || f[i] != 0f && !(f[i] == 2f && (i == 9 || i == 13 || i == 14 || i == 15 || i == 20 || i == 23 || i == 33)) && !(i == 24 && f[i] == 1f) && !(i == 10 && f[i] == 1.5f)).Select(i => $"{Scene.NAMES[i]} {f[i]:0.00}"))}"); }
      }
      if (first && !faulted) { Console.WriteLine($"OVERRUNS {seed} {overruns}"); Console.WriteLine($"JOLTS {seed} {jolts.n} walking {jolts.slow}"); Console.WriteLine($"GAVEUP {seed} planned {s.turnsPlanned} arrived {s.arrivals}: {string.Join("; ", s.turnsGivenUp.Select(q => $"{q.Value} {q.Key}"))}"); Console.WriteLine(FormattableString.Invariant($"PUTDOWN {seed} {downs} times, the last {(downs > 0 ? $"{(60 * 60 * minutes - downAt) / 60f:0.0} s before the end" : "never")}")); Console.WriteLine(FormattableString.Invariant($"FIRST {seed} {(drive ? s.modelKm * 1000 : odo):0} {60 * minutes} - none")); firsts.Add(drive ? s.modelKm * 1000 : odo); }
      km += s.modelKm; time += s.modelTime; guard += s.guardTime; own += s.ownTime; takes += s.takeovers; crashes += s.crashes - c0; noAns += s.noAnswers;
    }
    if (drive) Console.WriteLine($"PLAN drive: {km:0.00} km by it, {takes} takeovers = {(takes > 0 ? km * 1000 / takes : km * 1000):0} m a takeover, at the wheel {100 * time / Mathf.Max(1, time + guard):0}%, the autopilot's own parts {own:0} s of {time + guard + own:0}, crashes {crashes}; {string.Join(", ", why.Select(p => p.Key + " " + p.Value))}");
    if (drive) for (int q = 0; q < 2; q++) Console.WriteLine(FormattableString.Invariant($"TURNS {(q == 0 ? "left" : "right")} {turns[q, 0]} someone on its crossing {turns[q, 1]} over 3 m/s for 1 s there {turns[q, 2]} touched {turns[q, 3]} over the pace by 1 m/s {turns[q, 4]} most over {turnTop[q]:0.0} nearest {turnNear[q]:0.00}"));
    if (drive) for (int q = 0; q < 2; q++) Console.WriteLine($"LATE {(q == 0 ? "left" : "right")} {string.Join(" ", lates[q].Select(x => FormattableString.Invariant($"{x:0.00}")))}");
    if (first && firsts.Count > 0) { firsts.Sort(); Console.WriteLine($"PLAN first fault: {firsts.Count} drives, median {firsts[firsts.Count / 2]:0} m, worst {firsts[0]:0} m, best {firsts[^1]:0} m"); }
    if (bw != null) Console.WriteLine($"EVENTS the car ahead braked hard {hards} times, stood over a red line {overs} times, it was pushed off its way {kicks} times ({aimed} of them towards something standing), it was brought to a stand {stalls} times and stopped short {shorts} times, too fast in a turn {rushes} times, held standing in one {holds} times");
    if (bw != null) Console.WriteLine($"SLOWROWS {slowRows} of {rows}");
    if (bw != null) Console.WriteLine("ROWS " + string.Join(", ", parts.Select(kv => $"{kv.Key} {kv.Value}")));
    if (tally != null) foreach (var kv in tally) Console.WriteLine($"HELD {kv.Value} {kv.Key}");
    SayLines();
    if (drive) Console.WriteLine(FormattableString.Invariant($"PLANSUM {km:0.000} {takes} {time:0.0} {guard:0.0} {own:0.0} {crashes} {noAns}"));
    if (bw != null) Console.WriteLine($"PLAN {mode}: {rows} rows of {Scene.N}+3 to {outFile}");
  }
  // Are two drives the same one? HASHTEST=<first>-<last>,...  A line a seed: everything's place at the start (to 10 cm) and after
  // HASHSECS (35) s with the autopilot, each as one number, and where the ego car set off. No results of the drive are looked at.
  // PARITY=1 ./h.exe > here.txt   the same three drives (day, rain, night) as Unity's Capture.Parity writes to unity/Captures/parity_unity.txt.
  static void Parity() {
            foreach (uint seed in new[] { 48900u, 48902u, 48903u })
            {
                var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s); s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people;
                s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.StartSomewhere(); var net = LoadPlanner();
                var log = new System.Text.StringBuilder(); var ci = System.Globalization.CultureInfo.InvariantCulture; bool rain = seed % 4 == 2, night = seed % 4 == 3;
                s.modelDrives = s.modelStops = s.modelSigns = s.modelRound = true;
                for (int k = 0; k < 60 * 180; k++)
                {
                    s.Step(1f / 60f);
                    s.people.SetMood(rain ? 2 : night ? 3 : 0, rain || night); s.SetSight(night, rain); s.people.Update(s.time);
                    if (net.Due(s)) { s.modelCommand = net.Drive(s); s.modelStamp = s.time; }
                    if (k % 30 != 29) continue;
                    double cars = 0, folk = 0; int seen = 0; foreach (var o in s.traffic.npcs) cars += o.x + o.z; foreach (var w in s.people.all) if (w.active) folk += w.x + w.z; foreach (var t in s.perception.tracks) if (t.seen) seen++;
                    log.AppendLine(string.Format(ci, "{0} {1:0.00} {2:0.000} {3:0.000} {4:0.0000} {5:0.000} {6:0.000} {7:0.000} {8} {9:0.00} {10:0.00} {11} {12}", seed, s.time, s.ego.x, s.ego.z, s.ego.heading, s.ego.v, s.modelCommand.accel, s.modelCommand.steer, seen, cars, folk, s.takeovers, s.crashes));
                }
                Console.Write(log);
            }
  }

  /// <summary>FILM=1: the drive that Video.ModelDrive films in Unity (seed 11; 45 s day, 25 s night, 25 s rain), without the pictures: every half second the speed and how far
  /// its nose is short of the stop line (under 0: over it), and how far the car may creep over a side road's line to look.</summary>
  static void Film() {
    uint seed = 11; var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s); s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people;
    s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt; s.StartSomewhere(); var net = LoadPlanner();
    s.modelDrives = s.modelStops = s.modelSigns = s.modelRound = true; int f = 0;
    foreach (var (secs, mood) in new[] { (45, 0), (25, 3), (25, 2) }) {
      void Look() { s.people.SetMood(mood, mood > 1); s.SetSight(mood == 3, mood == 2); s.people.Update(s.time); }
      Look();
      for (int i = 0; i < secs * 15; i++, f++) {
        for (int k = 0; k < 4; k++) { s.Step(1f / 60f); if (net.Due(s)) { s.modelCommand = net.Drive(s); s.modelStamp = s.time; } }
        Look();
        if (i % 8 == 0) { var st = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z), -8f); Console.WriteLine(FormattableString.Invariant($"{f:00000} {s.time:0.0} s {s.ego.v:0.0} m/s to the line {st.dist:0.00} creep {Autopilot.SideCreep:0.00} at ({s.ego.x:0.0},{s.ego.z:0.0}) asked {s.modelCommand.accel:0.0} takeovers {s.takeovers}")); }
      }
    }
  }

  static void HashTest() {
    static ulong H(Simulation s) { ulong h = 14695981039346656037UL; void Add(float v) { h ^= (ulong)(long)Mathf.RoundToInt(v * 10f); h *= 1099511628211UL; } Add(s.ego.x); Add(s.ego.z); foreach (var o in s.traffic.npcs) { Add(o.x); Add(o.z); } return h; }
    int secs = int.Parse(Environment.GetEnvironmentVariable("HASHSECS") ?? "35");
    foreach (var part in Environment.GetEnvironmentVariable("HASHTEST").Split(',')) { var ends = part.Split('-');
      for (uint seed = uint.Parse(ends[0]); seed <= uint.Parse(ends[ends.Length - 1]); seed++) {
        var s = new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u); City(s);
        s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
        s.StartSomewhere(); SeedSight(s, seed); s.autoDest = seed % 2 == 0; if (!s.autoDest) s.ClearDestination();
        ulong h0 = H(s); float x = s.ego.x, z = s.ego.z; int d = s.route.dir; var ax = s.route.axis; for (int k = 0; k < 60 * secs; k++) Go(s);
        Console.WriteLine(FormattableString.Invariant($"HASH {seed} {h0:x} {H(s):x} {x:0.0} {z:0.0} {ax}{d} {s.ego.x:0.0} {s.ego.z:0.0}"));
      } }
  }
  // GLOOK=<steps>: in the exam the safety driver compares the model with the autopilot only at those steps, whatever the model's own rate.
  /// <summary>Who drove into whom, by a rule written down before any result (round 14): "it drove into the car" when the car stood (under 0.3 m/s),
  /// or had kept to its lane for 2 s (no change, no turn, within 0.6 m of the middle) and the other was not in that lane 2 s before, or came from
  /// behind faster. Everything else: "the car drove into it".</summary>
  static float LaneMid(Route r, int lane) => World.RoadPos(r.road) + (r.axis == Axis.NS ? -1f : 1f) * r.dir * World.LANE_OFFSETS[lane];
  class Hits {
    class Was { public float across, along, v, vNow; }
    readonly Dictionary<Npc, Queue<Was>> near = new Dictionary<Npc, Queue<Was>>(); float steady; Route on;
    public void Step(Simulation s) {
      float al = s.route.Along(s.ego.x, s.ego.z), off = s.route.Across(s.ego.x, s.ego.z) - s.route.LaneCentre();
      if (on.axis != s.route.axis || on.road != s.route.road || on.dir != s.route.dir || on.lane != s.route.lane) { near.Clear(); steady = 0f; on = s.route; }
      steady = !s.plan.active && !s.route.Changing && Mathf.Abs(off) < 0.6f ? steady + 1f / 60f : 0f;
      foreach (var n in s.traffic.everything) {
        float a = (s.route.Along(n.x, n.z) - al) * s.route.dir;
        if (Mathf.Abs(a) > 40f || Mathf.Abs(n.x - s.ego.x) + Mathf.Abs(n.z - s.ego.z) > 60f) { near.Remove(n); continue; }
        if (!near.TryGetValue(n, out var q)) near[n] = q = new Queue<Was>();
        q.Enqueue(new Was { across = s.route.Across(n.x, n.z) - s.route.LaneCentre(), along = a, v = n.v }); if (q.Count > 121) q.Dequeue();
      }
    }
    public string Who(Simulation s) {
      Npc hit = null; float best = 99f;
      foreach (var n in s.traffic.everything) { float d = Mathf.Sqrt((n.x - s.ego.x) * (n.x - s.ego.x) + (n.z - s.ego.z) * (n.z - s.ego.z)) - n.halfL; if (d < best) { best = d; hit = n; } }
      float ev = Mathf.Abs(s.lastTouchSpeed); if (hit == null || !near.TryGetValue(hit, out var q)) return FormattableString.Invariant($"the car drove into it: {s.lastTouchWhat}, car at {ev:0.0} m/s");
      var l = q.ToArray(); var then = l[0]; float nv = l[Math.Max(0, l.Length - 2)].v; // (stopped by the touch itself in the last one)
      bool inJ = false; for (int q0 = 0; q0 < World.N_ROADS; q0++) if (Mathf.Abs(s.route.Along(s.ego.x, s.ego.z) - World.RoadPos(q0)) < World.HALF) inJ = true;
      bool fromBehind = then.along < -4f && nv > ev, cameIn = Mathf.Abs(then.across) > 1.9f;
      bool its = !hit.still && (ev < 0.3f || steady >= 2f && (cameIn || fromBehind));
      return FormattableString.Invariant($"{(its ? "it drove into the car" : "the car drove into it")}: {s.lastTouchWhat}, car at {ev:0.0} m/s, it at {nv:0.0}, 2 s before {then.along:0.0} ahead {then.across:0.0} across, kept to its lane {Mathf.Min(steady, 99f):0.0} s, {(inJ ? "in a junction" : "on the road")}{(s.plan.active ? ", turning" : s.route.Changing ? ", changing lanes" : "")}, {Mathf.Abs(s.route.Across(s.ego.x, s.ego.z) - s.route.LaneCentre()):0.0} m off its line");
    }
  }
  static readonly int guardLook = int.Parse(Environment.GetEnvironmentVariable("GLOOK") ?? "0");
  static int slowRows;
  static readonly int examEvery = int.Parse(Environment.GetEnvironmentVariable("PEVERY") ?? "3");
  static void Main(string[] a) { Run(a); SayKerbs(); }
  static void Run(string[] a) {
  if (Environment.GetEnvironmentVariable("LOOKSET") is string lk) { Simulation.LookGap = float.Parse(lk.Split(',')[0], System.Globalization.CultureInfo.InvariantCulture); Simulation.LookBrake = float.Parse(lk.Split(',')[1], System.Globalization.CultureInfo.InvariantCulture); }
  if (Environment.GetEnvironmentVariable("MOTOREACH") is string mr) Perception.MotoReach = float.Parse(mr, System.Globalization.CultureInfo.InvariantCulture);
  if (Environment.GetEnvironmentVariable("REDOFF") != null) Autopilot.LookAtRed = false; // the autopilot that drove on in a late yellow, without asking whether it would still be yellow at the line
  if (Environment.GetEnvironmentVariable("LOOKOFF") != null) Simulation.LookAgain = false; // the autopilot that does not look at the main road again once over the line
  if (Environment.GetEnvironmentVariable("PEVERY") is string pe) PlannerNet.Every = int.Parse(pe) / 60f;
  if (Environment.GetEnvironmentVariable("PWALK") is string walk) PlannerNet.WALK = float.Parse(walk); // m/s: under it always five answers a second (0: the same rate at any speed) // steps between the model's answers, in every test
  // WAYTEST=<seed,seed>: the way drawn on the screen (WayAhead) against the way then driven: no jump, no kink, starts at the car, and
  // the car's own track over the next 3 s lies on it.
  if (Environment.GetEnvironmentVariable("WAYTEST") is string wt) {
    int n = 0, jumps = 0, kinks = 0, off = 0, empty = 0; float mJump = 0, mKink = 0, mStart = 0; var apart = new List<float>(); string worst = ""; float mApart = 0;
    foreach (var sd in wt.Split(',').Select(uint.Parse)) {
      var cs = new Simulation(sd * 747796405u + 2891336453u | 1u, sd * 2654435761u | 1u); City(cs); cs.StartSomewhere();
      var held = new Queue<(float t, List<Vector2> way, string at)>();
      for (int k = 0; k < 60 * 240; k++) {
        cs.Step(1f / 60f); var me = new Vector2(cs.ego.x, cs.ego.z); if (k % 15 != 0) continue;
        if (!cs.hasDest) { held.Clear(); continue; }
        var w = cs.WayAhead(); n++; if (w.Count < 2) { empty++; if (Environment.GetEnvironmentVariable("TDBG") != null) Console.WriteLine(FormattableString.Invariant($"   none t {cs.time:0.0} v {cs.ego.v:0.0} to go {cs.NavDistance():0.0} dest {(cs.Dest - me).magnitude:0.0} since arrived {cs.time - cs.arrivedAt:0.0} nav {cs.NavPath().Count} turn {cs.plan.active}")); continue; }
        mStart = Mathf.Max(mStart, Mathf.Abs((w[0] - me).magnitude - (cs.plan.active ? 0f : World.CAR_HALF_L)));
        for (int i = 2; i < w.Count; i++) { var da = w[i - 1] - w[i - 2]; var db = w[i] - w[i - 1]; float turn = Vector2.Angle(da, db); if (turn > 25f) kinks++; if (turn > mKink) mKink = turn; }
        while (held.Count > 0 && cs.time - held.Peek().t > 3f) held.Dequeue();
        if (held.Count > 0 && cs.time - held.Peek().t > 2.7f && cs.ego.v > 1f) {
          var (_, h, at) = held.Peek(); float best = 1e9f; for (int i = 1; i < h.Count; i++) { var ab = h[i] - h[i - 1]; float u = Mathf.Clamp01(Vector2.Dot(me - h[i - 1], ab) / Mathf.Max(1e-4f, ab.sqrMagnitude)); best = Mathf.Min(best, (h[i - 1] + ab * u - me).magnitude); }
          apart.Add(best); if (best > 2f) off++; if (best > mApart) { mApart = best; worst = at; }
        }
        held.Enqueue((cs.time, w, $"seed {sd} t {cs.time:0.0} turn {cs.plan.turn} active {cs.plan.active} round {cs.plan.round} changing {cs.route.Changing}"));
      }
    }
    apart.Sort(); Console.WriteLine(FormattableString.Invariant($"WAYTEST ways {n} (empty {empty}) kinks over 25 deg {kinks}, most {mKink:0} | start off the nose by at most {mStart:0.0} m | the car 3 s later: median {apart[apart.Count / 2]:0.00} m off it, 95 in 100 under {apart[apart.Count * 95 / 100]:0.00}, over 2 m {off} of {apart.Count}, most {mApart:0.0} ({worst})"));
    return;
  }
  // COSTTEST=<weights>: what one answer of the model costs (the inputs, then the net), over two minutes of driving in five towns.
  if (Environment.GetEnvironmentVariable("COSTTEST") is string cost) {
    var net = PlannerNet.Load(System.IO.File.ReadAllBytes(cost)); var fe = new float[Scene.N]; var a1 = new List<double>(); var a2 = new List<double>(); var st = new List<double>();
    foreach (uint sd in new uint[] { 9101, 9102, 9103, 9104, 9105 }) {
      var cs = new Simulation(sd * 747796405u + 2891336453u | 1u, sd * 2654435761u | 1u); City(cs); cs.StartSomewhere();
      for (int k = 0; k < 7200; k++) {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); cs.Step(1f / 60f); long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
        Scene.Features(cs, fe); long t2 = System.Diagnostics.Stopwatch.GetTimestamp(); net.Run(fe); long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency; if (k > 600) { st.Add((t1 - t0) * ms); a1.Add((t2 - t1) * ms); a2.Add((t3 - t2) * ms); }
      }
    }
    foreach (var (nm, l) in new[] { ("a step of the simulation", st), ("the inputs", a1), ("the net", a2) }) { l.Sort(); Console.WriteLine(FormattableString.Invariant($"COST {nm}: median {l[l.Count / 2]:0.000} ms, 99 in 100 under {l[l.Count * 99 / 100]:0.000}, mean {l.Average():0.000}")); }
    return;
  }
  if (Environment.GetEnvironmentVariable("ECUT") == "old") { Exam.CutBrake = 4.5f; Exam.CutFails = false; } // the exam's marking before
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
  if (Environment.GetEnvironmentVariable("PARITY") != null) { Parity(); return; }
  if (Environment.GetEnvironmentVariable("FILM") != null) { Film(); return; }
  if (Environment.GetEnvironmentVariable("HASHTEST") != null) { HashTest(); return; }
  if (Environment.GetEnvironmentVariable("QUEUETEST") != null) { BesideTest(false); return; }
  if (Environment.GetEnvironmentVariable("TAILTEST") != null) { BesideTest(true); return; }
  if (Environment.GetEnvironmentVariable("SIDETEST") != null) { SideTest(); return; }
  if (Environment.GetEnvironmentVariable("MERGETEST") != null) { MergeTest(); return; }
  if (Environment.GetEnvironmentVariable("OVERTEST") != null) { OverTest(); return; }
  if (Environment.GetEnvironmentVariable("CROSSTEST") != null) { CrossTest(); return; }
  if (Environment.GetEnvironmentVariable("EDGETEST") != null) { EdgeTest(); return; }
  if (Environment.GetEnvironmentVariable("ANGLETEST") != null) { AngleTest(); return; }
  if (Environment.GetEnvironmentVariable("PASSTEST") != null) { PassTest(); return; }
  if (Environment.GetEnvironmentVariable("OPPTEST") != null) { OppTest(); return; }
  if (Environment.GetEnvironmentVariable("YELLOWTEST") != null) { YellowTest(); return; }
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
    s.people = new Walkers(s.obstacles, KeepOff, seed); s.traffic.people = s.people; s.people.AddBusRiders(s.traffic.busStops); s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
    if (seed != 0) s.StartSomewhere();
    s.SetSight(Environment.GetEnvironmentVariable("NIGHT") != null, Environment.GetEnvironmentVariable("RAIN") != null);
    string jumpWas = "";
    var through = new Dictionary<(Axis, int, int), float>(); bool revWas = false; int backs = 0; string stoodWhy = ""; int lastC = 0, lastR = 0, lastT = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); float px = s.ego.x, pz = s.ego.z, moved = 0, still = 0, worst = 0; int jumps = 0; var lanes = new int[2]; int lastLC = 0, blind = 0, riders = 0; float riderGap = 99f; var wasOn = new HashSet<Walkers.Walker>(); float splitSec = 0, dwellSec = 0, zebraStill = 0, zebraCreep = 0, creepBlock = 0, creepPass = 0, creepGap = 99f, bikeGap = 99f; float zebraAt = -1; int beasts = 0; float beastGap = 99f, beastV = 0f; float overSec = 0f, vSum = 0f, vTop = 0f; int vN = 0; var beastOn = new HashSet<Walkers.Walker>(); int rov = 0; var rseen = new HashSet<long>();
    var greenT = new Dictionary<Npc, float>(); var told = new HashSet<(Npc, int)>(); var heldFor = new Dictionary<Walkers.Walker, float>(); int heldN = 0, heldOff = 0; float heldT = 0f;
    for (int k = 0; k < 60 * 60 * minutes; k++) {
      Go(s);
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
      // (Put somewhere else at the edge of the map: where from, and where it was meant to be going.)
      if (d > 5f) { jumps++; Console.WriteLine(FormattableString.Invariant($"JUMP {seed} t={s.time:0} from ({px:0},{pz:0}) {jumpWas} to ({s.ego.x:0},{s.ego.z:0})")); } else moved += d;
      jumpWas = FormattableString.Invariant($"{s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane}, plan {s.plan.turn} at {s.plan.at}, {(s.hasDest ? $"to {s.destAxis} r{s.destRoad} s {s.destS:0}" : "no destination")} auto {s.autoDest}, since the last junction's turn {s.turnsTaken}");
      px = s.ego.x; pz = s.ego.z;
      // The lock watch: a traffic vehicle at the head of whatever stands behind it (nothing standing within 9 m in front of it in
      // its lane) for a minute and a half, whether or not the ego has to do with it.
      // (At a side road's line and the roundabout 90 s; at lights as below.)
      // (WAITED, not LOCK: without lights, and someone on the other road drove through that junction in the last 90 s: a busy
      // main road that never leaves a gap. After three minutes STARVED, counted and bounded by itself, not a LOCK any more (29 Dec, after drive 122
      // of the new city was the first to reach it): a lock is vehicles holding each other up, which nothing but a change ends, and this car only had no gap.
      // Someone standing 90 s at an unlit junction nobody drives through is still a LOCK.)
      if (k % 30 == 0) foreach (var o in s.traffic.npcs) if (!o.still && o.v > 1f) for (int i = 0; i < World.N_ROADS; i++) if (Math.Abs(World.RoadPos(i) - o.s) < World.HALF) through[(o.axis, o.road, i)] = s.time;
      // At lights: the seconds of its own green it stood through with its way out free and nobody on the crossing before it. Twenty
      // are a lock (over one green: it is not going to move by itself); eight to twenty, and then on by itself, is HELD. (It was 32 s of standing: a car whose green went by behind a full road, or for someone crossing, was called one.)
      if (k % 30 == 0) foreach (var o in s.traffic.npcs) {
        if (o.still || o.standT < 1f || !AtLights(o)) {
          if (greenT.TryGetValue(o, out float stood) && stood >= 8f) Console.WriteLine(FormattableString.Invariant($"HELD {seed} t={s.time:0} kind {o.kind} {stood:0.0} s of its own green, then went on; ego {Mathf.Sqrt((o.x - s.ego.x) * (o.x - s.ego.x) + (o.z - s.ego.z) * (o.z - s.ego.z)):0} m off"));
          greenT.Remove(o); continue;
        }
        int ok = 0; for (int i = 0; i < World.N_ROADS; i++) if (Math.Abs(World.RoadPos(i) - o.s) < Math.Abs(World.RoadPos(ok) - o.s)) ok = i; float oJ = (World.RoadPos(ok) - o.s) * o.dir;
        if (Signals.State(o.axis == Axis.NS ? o.road : ok, o.axis == Axis.NS ? ok : o.road, o.axis, s.time) != OctoDrive.Light.Green) continue;
        if (s.traffic.npcs.Any(m => m != o && m.axis == o.axis && m.road == o.road && m.dir == o.dir && m.v < 1f && (m.s - o.s) * o.dir > oJ && (m.s - o.s) * o.dir < oJ + World.STOP_DIST + 8f)) continue;
        if (Autopilot.ZebraStop(o.axis, o.road, o.dir, o.s, s.people, o.halfL) < 40f) continue;
        greenT[o] = (greenT.TryGetValue(o, out float gt) ? gt : 0f) + 0.5f;
      }
      if (k % 60 == 0) foreach (var hn in s.traffic.npcs) if (!hn.still && hn.dwell <= 0f && (hn.standT >= 90f && hn.standT < 91f || hn.standT >= 180f && hn.standT < 181f || AtLights(hn) && greenT.TryGetValue(hn, out float hg) && hg >= 20f && hg < 21f && told.Add((hn, (int)(s.time / 20f))))) {
        Npc hf = null; foreach (var o in s.traffic.everything) if (o != hn && o.axis == hn.axis && o.road == hn.road && o.dir == hn.dir && o.lane == hn.lane && (o.s - hn.s) * hn.dir > 0f && (o.s - hn.s) * hn.dir - o.halfL - hn.halfL < 9f && o.v < 0.5f) hf = o;
        if (hf == null) { int hk = 0; for (int i = 0; i < World.N_ROADS; i++) if (Math.Abs(World.RoadPos(i) - hn.s) < Math.Abs(World.RoadPos(hk) - hn.s)) hk = i;
          // (And at lights, its way out full: something standing just past the junction. The one at that queue's head is the one to look at.)
          float hJ = (World.RoadPos(hk) - hn.s) * hn.dir; 
          bool busy = !AtLights(hn) && through.TryGetValue((hn.axis == Axis.NS ? Axis.EW : Axis.NS, hk, hn.road), out float last) && s.time - last < 90f;
          Console.WriteLine(FormattableString.Invariant($"{(!busy ? "LOCK" : hn.standT >= 180f ? "STARVED" : "WAITED")} {seed} t={s.time:0} kind {hn.kind} at ({hn.x:0.0},{hn.z:0.0}) {hn.axis} r{hn.road} d{hn.dir} lane {hn.lane} turn {hn.turn} turning {hn.turning} goAt {hn.goAt} {(World.RoadPos(hk) - hn.s) * hn.dir:0.0} m before junction {hk}{(Round.On(hn.axis, hn.road, hk) ? " (roundabout)" : Signals.SideRoad(hn.axis, hn.road, hk, out _) ? " (side road)" : "")}, ego {Mathf.Sqrt((s.ego.x - hn.x) * (s.ego.x - hn.x) + (s.ego.z - hn.z) * (s.ego.z - hn.z)):0} m off")); }
      }
      // Every stand of over half a minute: which drive, how long, where, and what it stood for (STOODWHY=1 asks the autopilot
      // again without the cars, without the people and car by car: not in a regression, asking could change what it does next).
      if (s.lastCommand.reverse && !revWas) { backs++; Console.WriteLine($"BACKED {seed} t={s.time:0} {WhyStands(s)}"); } revWas = s.lastCommand.reverse;
      if (s.ego.v >= 0.3f && still > 30f) Console.WriteLine($"STOOD {seed} {still:0} s until t={s.time:0} {stoodWhy}");
      still = s.ego.v < 0.3f ? still + 1f / 60f : 0f; worst = Math.Max(worst, still);
      if (Math.Abs(still - 30f) < 0.01f) stoodWhy = WhyStands(s);
      if (still > 59.99f && Math.Abs(still % 30f) < 0.0167f && Environment.GetEnvironmentVariable("STOODWHY") != null) { Console.WriteLine($"   after {still:0} s: {WhyStands(s)}"); Near(s); }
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
          { var fr = s.traffic.npcs.Where(n => n.axis == qa && n.road == qroad && n.dir == qd && n.s > q0 && n.s < q1).OrderBy(n => n.s * qd).LastOrDefault();
            if (fr != null) {
              foreach (var n in s.traffic.everything) if (n != fr && Mathf.Abs(n.X - fr.x) < 16f && Mathf.Abs(n.Z - fr.z) < 16f) Console.WriteLine(FormattableString.Invariant($"      near the front one ({fr.x:0.0},{fr.z:0.0}) split {fr.split:0.0} acc {fr.v:0.0}: kind {n.kind} still {n.still} at ({n.X:0.0},{n.Z:0.0}) h {n.Heading:0.0} v {n.V:0.0} {n.axis} r{n.road} d{n.dir} lane {n.lane} halfL {n.halfL:0.0}"));
              foreach (var w in s.people.all) if (w.active && Mathf.Abs(w.x - fr.x) < 14f && Mathf.Abs(w.z - fr.z) < 14f) Console.WriteLine(FormattableString.Invariant($"      near it on foot: ({w.x:0.0},{w.z:0.0}) speed {w.speed:0.0} stopped {w.stopped} state {w.state} on the road {w.OnCrossing} animal {w.animal} crosser {w.crosser}"));
            } }
      }
      // NEARBY=<t>: from then on, ten times a second for 14 s, every vehicle within 14 m and how much room there is to it.
      if (Environment.GetEnvironmentVariable("NEARBY") is string nby && k % 6 == 0 && s.time > float.Parse(nby) && s.time < float.Parse(nby) + 14f) foreach (var n in s.traffic.everything) if (Math.Abs(n.x - s.ego.x) < 14f && Math.Abs(n.z - s.ego.z) < 14f) {
        float room = 9f; for (float g = 0f; g < 9f; g += 0.05f) if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, World.CAR_HALF_L + g, World.CAR_HALF_W + g, n.x, n.z, n.heading, n.halfL, n.halfW)) { room = g; break; }
        Console.WriteLine(FormattableString.Invariant($"   t={s.time:0.0} ego ({s.ego.x:0.00},{s.ego.z:0.00}) h {s.ego.heading:0.00} v {s.ego.v:0.0}; kind {n.kind} ({n.x:0.00},{n.z:0.00}) h {n.heading:0.00} v {n.v:0.0} lane {n.lane} from {n.laneFrom} laneT {n.laneT:0.00} pull {n.pull:0.00} dwell {n.dwell:0.0} still {n.still} room {room:0.00}")); }
      if (Environment.GetEnvironmentVariable("TRACE") is string tr && k % 30 == 0 && s.time > float.Parse(tr) && s.time < float.Parse(tr) + 14f) { var st2 = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z)); Console.WriteLine($" t={s.time:0.0} ego ({s.ego.x:0.0},{s.ego.z:0.0}) h{s.ego.heading:0.00} v{s.ego.v:0.0} cmd a{s.lastCommand.accel:0.0} rev {s.lastCommand.reverse} lane {s.route.lane} chg {s.route.Changing} stop {st2.dist:0.0} {(st2.cross>=0? s.route.LightAt(st2.cross, s.time).ToString():"-")} plan {s.plan.turn}/{s.plan.active} stuck {s.stuckFor:0.0} red {s.redRuns} creep {Autopilot.SideCreep:0.0} ready {Autopilot.SideLineReady} go {Signals.EgoGoI},{Signals.EgoGoJ} held {s.traffic.WhyHeld}"); s.traffic.WhyHeld = ""; if (Environment.GetEnvironmentVariable("TNEAR") != null) Near(s); }
      if (s.touches != lastT) { lastT = s.touches; Console.WriteLine($"   TOUCH t={s.time:0.0} {s.lastTouchWhat} at {s.lastTouchSpeed:0.0} lane {s.route.lane} chg {s.route.Changing} rev {s.lastCommand.reverse} backing h{s.ego.heading:0.00}"); if (lastT == 1) Near(s); }
      if (s.redRuns != lastR) { lastR = s.redRuns; Console.WriteLine($"   RED t={s.time:0.0} v {s.ego.v:0.0} lane {s.route.lane} chg {s.route.Changing} plan {s.plan.turn}/{s.plan.active} at {s.plan.at} back {s.lastCommand.reverse}"); }
      if (s.crashes != lastC) { lastC = s.crashes; Console.WriteLine($"   CRASH t={s.time:0} {s.lastCrashWhat} at {s.lastCrashSpeed:0.0} m/s; route {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} changing {s.route.Changing} plan turn {s.plan.turn} active {s.plan.active} back {s.ego.v:0.0}"); Near(s); }
      if (Math.Abs(still - float.Parse(Environment.GetEnvironmentVariable("STUCKAT") ?? "40")) < 0.01f) { Console.WriteLine($"   STUCK t={s.time:0} ego ({s.ego.x:0},{s.ego.z:0}) h{s.ego.heading:0.00} route {s.route.axis} r{s.route.road} d{s.route.dir} lane {s.route.lane} changing {s.route.Changing} plan at {s.plan.at} turn {s.plan.turn} active {s.plan.active} go {s.plan.go} yield {s.plan.yielding} stuckFor {s.stuckFor:0}"); var st = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z)); WhyTurner(s); WhoHolds(s); Console.WriteLine($"      next stop {st.dist:0.0} m cross {st.cross} light {(st.cross>=0? s.route.LightAt(st.cross, s.time).ToString():"-")}"); Near(s); }
    }
    if (still > 30f) Console.WriteLine($"STOOD {seed} {still:0} s to the end t={s.time:0} {stoodWhy}");
    var c = s.perception.counts; Console.WriteLine($"   seen now: cars {c[0]} taxi {c[1]} parked {c[2]} people {c[3]} child {c[4]} light {c[5]} van {c[6]} works {c[7]}; tracks {s.perception.tracks.Count}; {sw.ElapsedMilliseconds} ms");
    Console.WriteLine($"   zebra still {zebraStill:0.0} s (last t={zebraAt:0}), creeping over one to look {zebraCreep:0.0} s (people held by it {creepBlock:0.0} s, people passing within 3 m {creepPass:0.0} s, closest {creepGap:0.00} m), closest bike pass {bikeGap:0.00} m, lane changes next to a two-wheeler {blind}, bus riders crossing {riders}, closest to one {riderGap:0.0} m");
    Console.WriteLine($"   animals crossing {beasts}, closest to one {beastGap:0.0} m (ego v {beastV:0.0})");
    Console.WriteLine($"   motos split {splitSec:0} s, buses at stops {dwellSec:0} s, stops {s.traffic.busStops.Count}");
    // JBUSY=1: how often the traffic drove into a junction that was not clear.
    if (Environment.GetEnvironmentVariable("JBUSY") != null) Console.WriteLine($"BUSY {seed} traffic drove into a junction with something across in it {s.traffic.busyRuns} times, fast and into crossing traffic {s.traffic.busyFast} , crashes {s.crashes}");
    if (s.blindMoments > 0) Console.WriteLine($"   BLIND {s.blindMoments} times about to hit something and not braking hard; the last: {s.blindWhat}");
    Console.WriteLine($"   BODY braked in a turn for {heldN} people, {heldT:0.0} s in all, {heldOff} of them not in the road within 5 s");
    Console.WriteLine($"   limits: over by 5+ km/h {overSec:0.0} s, mean moving {vSum / Math.Max(1, vN) * 3.6f:0} km/h, top {vTop * 3.6f:0} km/h; DUR stops {s.durStops}, DUR run {s.durRuns}, priority run {s.priorityRuns}; let out: by traffic {s.traffic.courtesies}, by ego {s.egoCourtesies}; creeps {s.creeps} reroutes {s.reroutes}; sirens met {s.evMet} held by ego {s.evHeld:0.0} s no-yield {s.evNoYield} held by traffic {s.traffic.evHeldByTraffic:0.0} s right pass {s.evRightPass} near {s.evRightPassNear}; roundabout: ego in {s.roundEntries} run {s.roundRuns}, traffic in {s.traffic.roundEntries}, overlaps {rov}");
    Console.WriteLine($"GAVEUP {seed} planned {s.turnsPlanned} arrived {s.arrivals}: {string.Join("; ", s.turnsGivenUp.Select(q => $"{q.Value} {q.Key}"))}");
    Console.WriteLine($"seed {seed,10}: crashes {s.crashes} touches {s.touches} red {s.redRuns} turns {s.turnsTaken} restarts {jumps} driven {moved / 1000f:0.0} km  longest stop {worst:0} s  left lane {100f * lanes[0] / (lanes[0] + lanes[1]):0}%  changes {s.laneChanges} overtakes {s.overtakes} arrived {s.arrivals}");
  }
}}
