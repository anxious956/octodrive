"""The planner model's learning loop on one page: metres between takeovers round by round, why the safety driver
took over, what each round was taught on, and the driving exam.

    python tools/plan_report.py      -> train/planner/report.html (and train/planner/curve.json)

Reads train/planner/curve.txt and data/planner/*.log as tools/headless/plan_loop.sh wrote them; with the logs gone
it draws the page from curve.json as last written.
"""
import html
import json
import re
from pathlib import Path

root = Path(__file__).resolve().parent.parent
out, data = root / "train" / "planner", root / "data" / "planner"

HELD = re.compile(r"wheel off by ([\d.]+) rad, pedal by ([\d.]+) m/s2; of (\d+) brakings (\d+)%")
DRIVE = re.compile(r"PLAN drive: ([\d.]+) km by it, (\d+) takeovers = \d+ m a takeover, at the wheel (\d+)%, the autopilot's own parts .*?, crashes (\d+); ?(.*)")
SUM = re.compile(r"PLANSUM ([\d.]+) (\d+) ([\d.]+) ([\d.]+) ([\d.]+) (\d+) (\d+)")
TAUGHT = re.compile(r"on the stations a model is taught ([\d.]+) / 100")
TOTAL = re.compile(r"^\s+([\d.]+) / 100\s+(\S.*)$", re.M)
FIRST = re.compile(r"^FIRST (\d+) (\d+) (\d+) (\S+) (.+)$", re.M)
STATION = re.compile(r"^\s+(\d+)\s+(\S.*?)\s+([\d.]+) / 10\b(.*)$", re.M)
FAULT = {"went through a red light": "kırmızıda geçti", "did not stop at a DUR sign": "DUR'da durmadı", "pulled out in front of a car": "bir arabanın önüne çıktı",
         "stood 20 s with the way clear": "önü boşken 20 sn durdu", "drove into a person": "insana çarptı", "drove into a dog": "köpeğe çarptı",
         "drove into a cat": "kediye çarptı", "drove into a cyclist": "bisikletliye çarptı", "drove into a motorbike": "motosiklete çarptı"}
NAMES = {1: "Kırmızı ışık", 2: "Yaya geçidi", 3: "Okul bölgesi", 4: "DUR levhası", 5: "Göbek", 6: "Yol çalışması", 7: "Arkadan ambulans", 8: "Durakta otobüs",
         9: "Yola fırlayan köpek", 10: "Işıkta sola dönüş", 11: "Sağa dönüş, yayalar", 12: "Gece", 13: "Öndeki araç ani fren", 14: "Sarı ışık", 15: "Acil duruş"}
TR = {"not braking": "fren yapmadı", "not moving": "kalkmadı", "leaving its lane": "şeridinden çıktı", "leaving its turn": "dönüşten çıktı",
      "too fast for the turn": "dönüşe hızlı girdi", "steering away": "direksiyonu kırdı", "no answer from the model": "model cevap vermedi",
      "backing up": "geri manevra (otopilotun işi)", "too close": "çok yaklaştı"}


def drives(tag):
    """All the runs of one tag (t0: round 0 tried on the test drives; d0: round 0 driving to learn) added up."""
    km = takes = crashes = 0; wheel = guard = 0.0; reasons = {}
    logs = sorted(data.glob(f"{tag}_*.log"))
    for f in logs:
        text = f.read_text(encoding="utf-8", errors="replace")
        s, d = SUM.search(text), DRIVE.search(text)
        if not s:
            continue
        km += float(s.group(1)); takes += int(s.group(2)); wheel += float(s.group(3)); guard += float(s.group(4)); crashes += int(s.group(6))
        for part in (d.group(5).split(",") if d else []):
            name, _, n = part.strip().rpartition(" ")
            if name:
                reasons[name] = reasons.get(name, 0) + int(n)
    if not logs or km == 0:
        return None
    helps = [int(m.group(1)) for f in logs for m in [re.search(r"^HELPS (\d+)", f.read_text(encoding="utf-8", errors="replace"), re.M)] if m]
    return {"km": round(km, 2), "takes": takes, "metres": round(km * 1000 / takes) if takes else round(km * 1000),
            "share": round(100 * wheel / (wheel + guard + 1e-3)), "crashes": crashes, "reasons": reasons, "helps": sum(helps) if helps else None}


# The 81 inputs by what they are: the critic's point is that a model fed the autopilot's own judgements is partly a
# copy of it, so the page says which inputs are which.
KINDS = [
    ("Gözlem", "sensörün verebileceği ham bilgi (tek istisna: otobüsün arkasındaki araçlar da sayılıyor, gerçek sensör onları göremezdi)", "0-6, 10-20, 23, 27, 34, 62, 67, 74, 77-79",
     "yolun 5–16 m ilerideki kıvrımı, hız ve izin verilen hız, öndeki aracın uzaklığı ve hızı, yoldaki ve yola yakın yaya, çizgiye uzaklık, ışığın rengi, levha, geçide uzaklık, görüş, dur komutu, şeridinin bitişine ve yerinden kalkmayacak engele uzaklık, yandan gelen (sola dönerken karşıdan gelen) aracın yoluna uzaklık ve kaç saniye sonra geleceği; hızlanıyorsa 2,2 m/s² ile hızlandığı varsayılır"),
    ("Rota ve manevra", "simülasyonun kararı: nereye gidileceği, hangi dönüş, hangi şerit", "7-9, 28-33, 60",
     "dönüşte mi, hangi yana, dönüşe uzaklık, komut (sol / düz / sağ / şerit değiştir), hedefe uzaklık, dönmek için kaç saniyedir bekliyor"),
    ("Gözlemden hesap", "ham bilgiden sabit bir formülle", "35-42, 44-50, 52, 53, 58, 59, 75, 76, 80",
     "her engel için «durmak ne kadar sert fren ister» (v² / 2·mesafe) ve «tam önünde mi» (3 m içinde); göbek için hız fazlası. Yaya ve engelin ikisi (38, 47) dönüşün içinde kısmen otopilotun yargısıdır: gövdesinin birine yaklaştığını otopilotun hesabı söyler"),
    ("Otopilotun yargısı", "otopilotun kendi kuralının sonucu, hazır verilir", "21, 22, 24-26, 43, 51, 54-57, 61, 63-66, 68-73",
     "dönüşte otopilotun hızına göre fazlalık, dönüşün geçidinde otopilotun durduğu yere uzaklık, kavşak dolu, kavşağın ötesinde yer yok, karşıdan gelen kaç saniye uzakta (otopilotun saydığı araçlar), dönüşten sonra yer yok, dönüşün geçidinde biri var, boş bırakılacak geçit, karşıdaki sola dönen önce geçer, çizgiyi geçmiş bekliyor, levhada bakmak için ilerleme, saniyesini durdu, direksiyonun gösterdiği yay boyunca gövdesi neye değecek, sarıda durmak için çok geç"),
]


def span(text):
    n = 0
    for part in text.split(","):
        a, _, b = part.strip().partition("-")
        n += int(b or a) - int(a) + 1
    return n


def firsts(tag):
    """Drives alone, each ended at its first serious fault: how far each got and what the fault was."""
    rows = []
    for f in sorted(data.glob(f"{tag}_*.log")):
        for seed, m, sec, part, what in FIRST.findall(f.read_text(encoding="utf-8", errors="replace")):
            rows.append({"seed": int(seed), "m": int(m), "s": int(sec), "part": part, "fault": None if what.strip() == "none" else what.strip()})
    if not rows:
        return None
    faults = {}
    for r in rows:
        if r["fault"]:
            key = ("crashed" if r["fault"].startswith("crashed") else r["fault"]) + ("|untaught" if r["part"] == "untaught" else "")
            faults[key] = faults.get(key, 0) + 1
    km = sum(r["m"] for r in rows) / 1000
    n = sum(1 for r in rows if r["fault"])
    clean = sorted(r["m"] for r in rows)
    return {"drives": len(rows), "km": round(km, 1), "hours": round(sum(r["s"] for r in rows) / 3600, 1), "faulted": n,
            "km_per_fault": round(km / n, 1) if n else None, "median_m": clean[len(clean) // 2], "faults": faults}


def stations(text):
    """Per station over the forms of one exam file: the marks, and how often it was not finished or failed outright."""
    got = {}
    for k, _, marks, rest in STATION.findall(text):
        g = got.setdefault(int(k), {"marks": [], "unfinished": 0})
        g["marks"].append(float(marks)); g["unfinished"] += "not finished" in rest
    return {k: v for k, v in sorted(got.items())}


def gather():
    rounds = []
    k = 0
    while True:
        test = drives(f"t{k}")
        if test is None:
            break
        r = {"round": k, "test": test, "learn": drives(f"d{k}")}
        j = out / f"planner_{k}.bytes.json"
        if j.exists():
            r["taught"] = json.loads(j.read_text())
        rounds.append(r)
        k += 1
    # Round 13 (its kept model is 13h), measured on today's build: the car is longer, the traffic and the autopilot are
    # others than in rounds 0-8. Round 12 beside it on the same build; rounds 9-11 were never driven on the 16 test drives.
    for n, name in ((12, "12"), (13, "13h")):
        if drives(f"t{n}"):
            r = {"round": n, "test": drives(f"t{n}"), "learn": drives(f"d{n}")}
            j = out / f"planner_{name}.bytes.json"
            if j.exists():
                r["taught"] = json.loads(j.read_text())
            rounds.append(r)
    exam = {}
    for key in ("guarded", "alone"):
        f = data / f"exam_{key}.txt"
        if f.exists():
            text = f.read_text(encoding="utf-8", errors="replace")
            t = TAUGHT.search(text)
            exam[key] = {"taught": float(t.group(1)) if t else None, "forms": [[float(a), b.strip()] for a, b in TOTAL.findall(text)], "stations": stations(text)}
    # The same 16 drives with no model at all, and with the autopilot's own answers standing in for one.
    # Fresh drives (32, never used for anything) for the last rounds, and the last model with no safety driver.
    fresh = {str(r["round"]): drives(f"v{r['round']}") for r in rounds if drives(f"v{r['round']}")}
    # The round whose model is kept (train/planner/chosen.txt; the last one if nothing says otherwise): picked on the
    # 32 fresh drives, not on the test drives.
    pick = root / "train" / "planner" / "chosen.txt"
    chosen = int(pick.read_text().strip()) if pick.exists() else (rounds[-1]["round"] if rounds else 0)
    return {"rounds": rounds, "exam": exam, "none": drives("refnone"), "echo": drives("refecho"), "formula": drives("refformula"), "fresh": fresh,
            # Alone to the first serious fault, on 48 drives looked at once (9601-9648): the model kept, the one before it,
            # and the autopilot itself.
            "first": firsts("f96_13h"), "first_old": firsts("f96_12"), "first_auto": firsts("f96_auto"),
            "chosen": chosen,
            # 32 drives with the safety driver that nothing was chosen on (9701-9732): the model kept, the one before it, and the autopilot's answers.
            "untouched": drives("g97_13h"), "untouched_old": drives("g97_12"), "untouched_echo": drives("g97_echo")}


def esc(x):
    return html.escape(str(x))


def num(x, places=0):
    """A number as written in Turkish: 1.132 and 41,0."""
    return f"{x:,.{places}f}".replace(",", " ").replace(".", ",").replace(" ", ".")


def bars(rows):
    """Metres a takeover: one series, a bar a row, the value at its end; the two reference rows in grey."""
    top = max(r[1] for r in rows) or 1
    parts = []
    for i, (name, metres, note, ref) in enumerate(rows):
        w = max(6, round(500 * metres / top)); y = 12 + i * 40
        parts.append(f'<text x="0" y="{y + 18}" class="lab">{esc(name)}</text>'
                     f'<path d="M150 {y} h{w - 4} a4 4 0 0 1 4 4 v18 a4 4 0 0 1 -4 4 h-{w - 4} z" class="{"ref" if ref else "bar"}"><title>{esc(name)}: müdahale başına {num(metres)} m{esc(note)}</title></path>'
                     f'<text x="{158 + w}" y="{y + 18}" class="val">{num(metres)} m</text>')
    return f'<svg viewBox="0 0 760 {12 + len(rows) * 40}" role="img" aria-label="Turlara göre müdahale başına metre">{"".join(parts)}</svg>'


DRV = {"auto": "otopilot (her adımda)", "echo": "otopilotun cevabı (saniyede 5)", "12": "tur 12", "13": "tur 13", "13h": "tur 13h (seçilen)", "13n": "tur 13n"}


def table(head, rows):
    return ("<table class='wrap'><tr>" + "".join(f"<th{' class=n' if i else ''}>{h}</th>" for i, h in enumerate(head)) + "</tr>"
            + "".join("<tr>" + "".join(f"<td{' class=n' if i else ''}>{x}</td>" for i, x in enumerate(r)) + "</tr>" for r in rows) + "</table>")


def round13():
    """Round 13 beside round 12, from train/planner/round13.json: what it was chosen on, the staged tests, what it cannot say."""
    f = out / "round13.json"
    if not f.exists():
        return ""
    j = json.loads(f.read_text(encoding="utf-8")); st = j["staged"]; p = []
    say = lambda d: DRV[d]
    p.append("<h2>13. tur</h2><p class='note'><b>Buradan aşağısı eski deneme ortamından.</b> Unity'siz testler 21 Aralık'ın şehrini kullanıyordu (park etmiş 217 araç, oyunda 366); gece ve yağmurda görüş kısalmıyordu. 29 Aralık'ta düzeltildi: aşağıdaki sayılar yukarıdakilerle karşılaştırılmaz. 80 sürüşte (yaklaşık 100 km) olay görülmemesi, ancak «yaklaşık 33 km'de birden az» demektir.</p><p class='note'>Bu turda modele ilk kez dönüşte karşıdan gelen araç ve gövdesinin bir yayaya yaklaşması söyleniyor. Üç model eğitildi: 13 (bütün dersler), "
             "13h (aynı dersler, sert frenli anlar daha ağır) ve 13n (yalnız yeni dersler). Tur 12 karşıdan geleni girdi olarak hiç almıyordu: aradaki farkın bir kısmı girdinin farkıdır, öğrenmenin değil. "
             "Tek şehir var: denemeler yeni trafik demektir, yeni yol değil.</p>")
    rows = []
    for d, v in j["choose"].items():
        t, km = v["takes"], v["km"]
        rows.append([say(d), num(km, 1) + " km", t, num(1000 * km / max(1, t)) + " m", num(1000 * km / max(1, t - v["hits"])) + " m", v["crashes"], num(v["helps"] / km, 2)])
    p.append("<h2>Seçim: 32 sürüş, güvenlik şoförüyle</h2><p class='note'>13h buna ve aşağıdaki denemelere bakılarak seçildi. 21 ile 26 müdahale arasındaki fark tek başına şans olabilir. "
             "Bu tablo saniyede 5 karar verilirken ölçüldü.</p>"
             + table(["Direksiyondaki", "Yol", "Müdahale", "Müdahale başına", "«Çarpmak üzere» sayılmadan", "Kaza", "Otopilotun geri çektiği, km'de"], rows))
    p.append("<p class='note' style='margin-top:10px'>Seçim müdahale sayısına bakılarak yapıldı; 13h her yerde en iyi değil: 13 başka hızla yandan geçende (3'e 5) ve duran engelin yanında (0'a 2) daha iyi, yan yoldan çıkmada daha kötü (5'e 1). "
             "13n yalnız yeni derslerle eğitildi: müdahalesi 93. Eski dersler gerekli; zararları gösterilemedi.</p>")
    v12, v13 = j["choose"]["12"], j["choose"]["13h"]
    p.append("<p class='note' style='margin-top:10px'>Çizgide duruş (burnu çizgiye kaç metre kala): " + "; ".join(
             f"{say(d)}: yan yolda ortalama {num(v['side'][1] / max(1, v['side'][0]), 2)}, en az {num(v['side'][2], 2)}, ışıkta ortalama {num(v['red'][1] / max(1, v['red'][0]), 2)}, çizgiyi geçme {v['side'][3] + v['red'][3]}" for d, v in (("12", v12), ("13h", v13))) + ".</p>")
    cols = [d for d in ("auto", "echo", "12", "13", "13h", "13n")]
    row = lambda name, g: [name] + [g(st[d]) for d in cols]
    p.append("<h2>Sahnelenmiş denemeler</h2><p class='note' style='margin:10px 0'><b>Eski şehir, eski sayaç:</b> bunlar seçimde bakılan küme; gerçek oran daha kötü olabilir. Yandan geçenin öğretilmeyen türünde 13h burada 104'te 5, yeni 1664 vakada 87.</p><p class='note'>Normal sürüşte nadir görülen anlar bilerek kuruluyor. Güvenlik şoförü yok, sayılar değme sayısıdır; az olan iyi. Bu vakaların kendisi hiç öğretilmedi. <b>Model, durmaya yeri olan çocuğa 272 vakanın 4'ünde değiyor (en çok 3,8 m/s); otopilot hiç değmiyor.</b> Normal sürüşlerdeki «değme 0» bununla birlikte okunmalı. Bu tablo saniyede 5 kararla; oyundaki ayar aşağıda. "
             "«Öğretilen tür»: benzerleri derste vardı. «Öğretilmeyen tür»: yoktu.</p>"
             + table(["Öğretilen tür"] + [say(d) for d in cols], [
                 row("Yandan kırmızıda geçen araba (104)", lambda b: b["side"][0]),
                 row("Sola dönerken karşıdan kırmızıda geçen (104), ayraçta çarpma", lambda b: f"{b['over'][0]} ({b['over'][2]})"),
                 row("Dönüşün geçidinde yaya (624)", lambda b: b["people"][0]),
                 row("Yola koşan çocuk, durmaya yer var (yaklaşık 273)", lambda b: b["child_room"][0]),
                 row("Yola koşan çocuk, yer az ya da yok (yaklaşık 127)", lambda b: b["child_near"][0]),
                 row("Göbek çıkışında yaya (208), öndekinin ani freni, dört çeşit (416)", lambda b: b["ring"] + b["lead"])])
             + "<div style='height:14px'></div>"
             + table(["Öğretilmeyen tür"] + [say(d) for d in cols], [
                 row("Yandan geçen, başka hız ve uzaklıkla (104)", lambda b: b["side_new"][0]),
                 row("Karşıdan kırmızıda geçen + geçitte yaya (104): yayaya değme", lambda b: b["man"][0]),
                 row("aynı deneme: kırmızıda geçenle değme, ayraçta çarpma (en çok 2,2 m/s)", lambda b: f"{b['man'][3]} ({b['man'][4]})"),
                 row("Duran engelin yanından geçme (208)", lambda b: b["pass"][0]),
                 row("Yan yoldan ana yola çıkamayıp bekleyen (208)", lambda b: b["merge_stuck"])]))
    sets = [("12", "12"), ("13h", "13h")]
    tot = {}
    for d, _ in sets:
        t = drives("t12" if d == "12" else "t13")
        if t:
            tot[d] = (j["choose"][d]["takes"] + j["last"][d]["takes"] + t["takes"], j["choose"][d]["km"] + j["last"][d]["km"] + t["km"])
    j["sum"] = tot or j.get("sum") or {}
    if tot:
        f.write_text(json.dumps(j, indent=1), encoding="utf-8", newline="\n")
    if j["sum"]:
        a, b = j["sum"]["12"], j["sum"]["13h"]
        p.append(f"<h2>Normal sürüşte tur 12 ile aynı</h2><p class='note'>Güvenlik şoförüyle üç ayrı küme toplanınca (seçim 32, bakılmamış 32, test 16 sürüş): tur 12 {num(a[1], 0)} km'de {a[0]} müdahale, tur 13h {num(b[1], 0)} km'de {b[0]}. "
                 "Seçimde 13h, test sürüşlerinde tur 12 önde çıktı; ikisi de şans payının içinde. Bu turun kazancı normal sürüşte değil, yukarıdaki nadir ve tehlikeli anlarda.</p>")
    if j.get("rate"):
        r = j["rate"]
        p.append("<h2>Saniyede kaç karar?</h2><p class='note' style='margin:10px 0'><b>Eski şehir, eski sayaç:</b> «tek başına 9601–9648» satırında araba ve otobüse değme sayılmadı. Oyun o zaman modele kare başına bir kez soruyordu (saniyede 30 karede 15 cevap); düzeltildi, şimdi simülasyonun saatine göre. Yeni sayaçla yeniden ölçüldü: 14. tur bölümünün sonunda; karar aynı kaldı.</p><p class='note'>Model saniyede 5 karar verecek şekilde eğitildi. Aynı 13h, yeniden eğitilmeden, daha sık sorulunca durmaya yer varken çocuğa değmiyor. "
                 "Ama her hızda 20 karar, geçide son santimlerde yanaşırken gazla fren arasında gidip gelmeye yol açtı ve güvenlik şoförüyle sınav puanını düşürdü. "
                 "<b>Oyundaki ayar: saniyede 20, 1,5 m/s'nin altında 5.</b> Bir karar bu bilgisayarda (Unity dışında) ortalama 0,26 ms sürüyor.</p>"
                 + table(["Tur 13h"] + r["cols"], r["rows"])
                 + "<p class='note' style='margin-top:10px'>Koyulan ayar, bu tablodaki sonuçlara bakılarak seçildi: 9701–9732 artık bir ayar kümesidir, tarafsız ölçü değildir. Yürüme hızındaki gaz–fren kararsızlığı düzelmedi, seyrek sorularak gizlendi; çözümü 14. turun işi. Normal sürüşte kazanç yok, müdahale sayısı şans payı içinde aynı; karşıdan kırmızıda geçene değme de karar sıklığıyla azalmıyor. "
                 "«Boşuna fren» (girdilerde sebep yokken sert fren) sayacı yanlıştı: frenin sebebine, karar verildikten sonra bakıyordu. Düzeltince 9701–9732 sürüşlerinde tur 12 ve 13h'de 0, otopilotun cevabında 1.</p>"
                 + (f"<p class='note' style='margin-top:10px'>{r['note']}</p>" if r.get("note") else ""))
    if j.get("misses"):
        kinds = sorted({k for v in j["misses"].values() for k in v}, key=lambda k: -j["misses"]["13h"].get(k, [0])[0])
        p.append("<h2>«Fren yapmadı»: neye?</h2><p class='note'>Üç kümenin (80 sürüş) bütün «fren yapmadı» müdahaleleri. İstenen ve verilen: o anda otopilotun ve modelin pedalı (m/s², ortalama). Yarıya yakını yürüme hızında.</p>"
                 + table(["Neye"] + [f"{say(d)}: {x}" for d in ("12", "13h") for x in ("kez (2 m/s altında)", "istenen / verilen")], [
                     [k] + [x for d in ("12", "13h") for v in [j["misses"][d].get(k, [0, 0, 0, 0])] for x in (f"{v[0]} ({v[1]})", f"{num(v[2], 1)} / {num(v[3], 1)}")] for k in kinds]))
    p.append("""<h2>Bu tur neyi söylemiyor</h2><ul>
<li>Oyunun içinde hiç denenmedi; bütün sayılar Unity'siz denemelerden.</li>
<li>Beklenti önceden yazıldı: tek başına kaza 0, öne çıkma 0 ya da 1, korumalı 32 sürüşte 15–30 müdahale. İlk ikisi tuttu; müdahale 32 çıktı, önü boşken bir kez 20 saniye durma ise beklentide yoktu.</li>
<li>Eski derslerde eski otopilotun cevapları var; o zaman otopilot duvarın ve park etmiş arabaların arkasını biliyordu. Artık uymayan satırlar çıkarıldı. 152 eski kayıtta öndeki araca uzaklık 22 cm düzeltildi (araba 4,50 m sanılıyordu): duran aracın ardında ortanca aralık düzeltmeyle 3,97 m, yeni kayıtta 4,05 m.</li>
<li>Otobüsün arkasındaki araçlar girdilerde hâlâ görünüyor. Siren ve park etmiş araçların yanındaki 35 cm'lik açılma modele söylenmiyor.</li>
<li>Dönüşün içindeyken yandan gelen aracı ne otopilot ne model görüyor; bunun denemesi de yok.</li>
<li>Karşıdan geleni modele söyleyen girdi, otopilotun tepki verdiği 954 anın 947'sinde dolu. Kalan 7'sinin 6'sı dönüşün sonunda arkadan geçen araba, 1'i 18 m ötede yeni kalkan araba.</li>
<li>Girdilerin otopilotla uyuştuğu koda bir kez bakılarak karşılaştırıldı; bu bir kanıt değildir.</li>
<li>Duran aracın yanından geçerken direksiyonu az kırıp köşesine yürüme hızından yavaş değdiği oluyor (208'de 2).</li>
<li>Karşılıklı bekleme denemelerinde (şerit sonu, iki sola dönen) 13h 312 vakanın 1'ini bitiremedi, tur 12 de 1'ini; geri çekildikten sonra yolu açıkken 6 saniyeden uzun duruş ikisinde de 0.</li>
<li>Güvenlik şoförüyle sınavda (form 20–29) 13h 94,3, tur 12 95,5: burada 13h daha iyi değil.</li>
<li>Geri çekilirken kaldırıma çıkmama yalnız bir sahnelenmiş denemeyle ölçülüyor.</li></ul>""")
    return "".join(p)


def round15():
    """Round 15, from train/planner/round15.json: four models and the panel of the four, none held the limits written beforehand, so 13h stays."""
    f = out / "round15.json"
    if not f.exists():
        return ""
    j = json.loads(f.read_text(encoding="utf-8"))
    return ("<h2>15. tur: yeni modeller tehlikede çok daha iyi, ama sınırların hepsini tutan yok; oyunda 13h kalıyor</h2>"
            "<p class='note'>15a ve 15b aynı derslerle, yalnız şansları (tohum) farklı eğitildi; tutmadılar. 15b, şeridi biterken yan şerit doluysa beklemek yerine direksiyonu oraya kırıyordu; o sahnenin dersi eklendi, "
            "15c ve 15d eğitildi; onlar da tutmadı. 15p üçüncü ve son deneme: dördü birden cevap verir, araba cevapların ortancasını yapar. Bir satırda takıldı. "
            "Sınırlar sonuçlardan önce yazıldı, tutmayan kalın. <b>13h de bu sınırların dördünü tutmuyor</b>: sınır «ondan iyi» değil, «yeterince iyi» demek.</p>"
            "<p class='note'><b>Durmaya yarım metreden az yeri kalmışken koşan çocuğa değiyorlar: 13h 15'te 3, 15p 14'te 4; otopilot 13'te 0.</b> Yani kaçınılabilir. 16. turda modelin ilk işi bu ve yandan gelen araç.</p>"
            + table(["Yazılı sınır; ayraçta çarpma"] + j["cols"], j["limits"])
            + "<p class='note' style='margin-top:10px'><b>Tek bir eğitimin sonucu ne kadar oynuyor:</b> 15a ile 15b aynı ayar ve aynı ders. Birinde şerit sonunda 0 çarpma, öbüründe 15; yandan gelende 5 ile 8; müdahalede 36 ile 33. "
              "15a iki sınırı birer fazlayla aştı (müdahale 36, sınır 35; taşma 2, sınır 1). Buna karşılık ikinci ve üçüncü satırdaki iyileşme dördünde de aynı yönde: o, şans değil, derslerin kazancı.</p>"
            + table(["Yan yana, sınır değil"] + j["cols"], j["side"])
            + "<h2>15. tur neyi söylemiyor</h2><ul>" + "".join(f"<li>{x}</li>" for x in j["not"]) + "</ul>")


def round14():
    """Round 14, from train/planner/round14.json: none of its four models held the limits written beforehand, so 13h stays; and 13h's own rate with touches counted."""
    f = out / "round14.json"
    if not f.exists():
        return ""
    j = json.loads(f.read_text(encoding="utf-8")); p = []
    p.append("<h2>Oyundaki model tek başına ne kadar hata yapıyor</h2><p class='note'><b>13h tek başına 280,6 km'de 6 ciddi hata yaptı (46,8 km'de bir); otopilot aynı 48 sürüşte 302,4 km'de 1.</b> "
             "Hiç bakılmamış sürüşler (11400–11447, 30'ar dakika), yeni şehir, oyunun havaları. Aralık geniş: 6 olaydan gerçek oran kabaca 20 ile 130 km'de bir arasında olabilir.</p>"
             + table(["Sürüş", "Ne oldu", "Arabanın hızı, km/sa"], j["alone"])
             + "<p class='note' style='margin-top:10px'><b>Düzeltme:</b> bu tarihe kadarki tek başına sürüşlerde arabaya ve otobüse değme sayılmıyordu. Aşağıdaki ve eski «değme yok» sözleri yalnız insan, hayvan, bisiklet ve motosiklet için doğru; "
             "araba ve otobüs için ölçülmedi. Otopilotun tek hatası da (8 km/sa) 11427 ile aynı: 5 m kalana kadar frene basmıyor; 11427'de de otopilotun o andaki cevabı modelinkiyle aynıydı. Altısı da sayıldı.</p>")
    p.append("<h2>14. tur: hiçbir model oyuna girmedi</h2><p class='note'>Yeni şehirde yeni dersler (saniyede 20 karar, yandan ve karşıdan gelenler) ve dört model: 14, 14h (sert frenler daha ağır), 14b ve 14bh (bir ek ders kümesiyle). "
             "Sınırlar sonuçlardan önce yazıldı; kalın yazılan tutmayan demektir. <b>Hiçbiri hepsini tutmadı, oyunda 13h kalıyor. 13h de bu sınırları tutmuyor:</b> yeni modeller nadir tehlikeli sahnelerin çoğunda ondan iyi (öğretilen türde, seçim kümesinde), ama normal sürüşte üçü daha çok müdahale istiyor (34, 35, 38'e karşı 24). "
             "Değme sayısı; ayraçta arabanın kendi hızıyla, 1,5 m/s üstünde çarptığı. İki model aynı derslerle bile çok farklı çıkıyor: tek bir eğitimin sonucundan «bu daha iyi» denemez.</p>"
             + table(["Yazılı sınır"] + j["cols"], j["limits"])
             + "<p class='note' style='margin-top:10px'>Bu sahnelere seçim yaparken bakıldı; sayılar modelin gerçek oranından iyi olabilir. Yalnız öğretilen türdeler.</p>"
             + table(["Yan yana, sınır değil"] + j["cols"], j["side"])
             + "<p class='note' style='margin-top:10px'>1664'lük satır önemli: bilmediği hız ve zamanlarda model öğretmeninin yaklaşık 30 katı değiyor (13h ile 14h: ortak 44, yalnız 13h 43, yalnız 14h 48; aralarında fark yok demektir). Öğretildiği türde otopilot kadar sert frenliyor; eksik olan dersin çeşidi. "
             "14h bu sahnede ilk ölçümde (104) sınırı aşmıştı; 1664 vakalık tek tekrar sonuç görüldükten sonra, ölçütü koşudan önce yazılarak yapıldı (13h'den en çok 8 fazla) ve tuttu. 14h'yi birleşmedeki 4 eledi.</p>"
             + "<h2>Güvenlik şoförüyle, aynı 32 sürüş (9701–9732)</h2><p class='note'>Kaza ve boşuna fren hepsinde 0. Güvenlik şoförü otopilotun kendi cevabından da 16 kez direksiyonu alıyor: şeritten çıkma diye saydıklarının 11'i de dönüşün bittiği anda ya da tam 3 saniye sonra, "
             "yavaş çıkan araba daha düzelmemişken. O yüzden müdahale sayısı bu tabanla birlikte okunmalı. Kullanılmış bir küme.</p>"
             + table(["Direksiyondaki", "Yol", "Müdahale", "şerit", "dönüş", "fren yapmadı", "çarpmak üzere", "kalkmadı"], j["guard"]))
    p.append("<h2>14. tur neyi söylemiyor</h2><ul>" + "".join(f"<li>{x}</li>" for x in j["not"]) + "</ul>")
    if j.get("rate"):
        p.append("<h2>Saniyede kaç karar, değmeler de sayılınca</h2><p class='note'>" + j["rate"]["note"] + "</p>" + table(["Tur 13h"] + j["rate"]["cols"], j["rate"]["rows"]))
    p.append("<p class='note' style='margin-top:10px'>Dersler yapı 110 ile kaydedildi, ölçümler 116–122 ile. Arada değişenler: motosikletler dönen ya da ilerleyen arabanın yanına sokulmuyor; araba yeniden konurken yayanın önüne bırakılmıyor ve şehrin dışına çıkmıyor; vazgeçilen dönüş şehrin dışına değil öteki dönüşe çevriliyor; aradaki motosiklet siren için kenara çekilmiyor; "
             "gerisi yalnız sayaç. 14. turdan önceki bütün sayılar eski şehirden ve eski sayaçtan, bunlarla karşılaştırılmaz.</p>")
    return "".join(p)


def rname(k):
    return "tur 13h" if k == 13 else f"tur {k}"


def page(c):
    rounds, parts = c["rounds"], []
    if not rounds:
        parts.append("<p>Henüz sonuç yok: <code>tools/headless/plan_loop.sh</code> çalışınca burası dolar.</p>")
    else:
        kept = next((r for r in rounds if r["round"] == c.get("chosen")), rounds[-1])
        first, last = rounds[0]["test"], kept["test"]
        best = max(rounds, key=lambda r: r["test"]["metres"])
        rows_taught = kept.get("taught", {}).get("rows", 0)
        un, uo = c.get("untouched"), c.get("untouched_old")   # the headline: the drives nothing was chosen on
        if (out / "round14.json").exists():
            tile = '<div class="tile"><div class="k">Tek başına, ciddi hata başına yol (tur 13h, oyundaki model)</div><div class="v">47 km</div><div class="s">280,6 km\'de 6 hata; otopilot 302,4 km\'de 1. Hiç bakılmamış 48 sürüş, yeni şehir, 29 Aralık</div></div>'
        elif un:
            tile = f'<div class="tile"><div class="k">Müdahale başına yol ({rname(kept["round"])}, hiç bakılmamış 32 sürüş)</div><div class="v">{num(un["metres"])} m</div><div class="s">' + (f'aynı sürüşlerde tur 12: {num(uo["metres"])} m (fark şans payında); ' if uo else "") + f'16 test sürüşünde {num(last["metres"])} m, tur 0: {num(first["metres"])} m</div></div>'
        else:
            tile = f'<div class="tile"><div class="k">Müdahale başına yol (tur {kept["round"]}, seçilen model)</div><div class="v">{num(last["metres"])} m</div><div class="s">tur 0: {num(first["metres"])} m; en iyi: tur {best["round"]}, {num(best["test"]["metres"])} m</div></div>'
        parts.append('<div class="tiles">'
                     + tile +
                     f'<div class="tile"><div class="k">Direksiyon modeldeydi (28 Aralık, eski şehir)</div><div class="v">%{last["share"]}</div><div class="s">kalanında güvenlik şoförü sürdü</div></div>'
                     f'<div class="tile"><div class="k">Öğrendiği sürüş (tur 13h, eski şehirde)</div><div class="v">{rows_taught / 5 / 60:.0f} dk</div><div class="s">{num(rows_taught)} an (saniyede 5), eğitimi {num(kept.get("taught", {}).get("seconds", 0))} sn</div></div>'
                     '</div>')
        parts.append(round15())
        parts.append(round14())
        parts.append(round13())
        none, echo = c.get("none"), c.get("echo")
        # (Round 13 comes from a later build: its bar stands beside the others', but the world changed in between.)
        chart = [("model yok (düz, gazsız)", none["metres"], f" ({none['km']:.2f} km, {none['takes']} müdahale)", True)] if none else []
        chart += [(rname(r["round"]) + (" (seçilen)" if r is kept and r is not rounds[-1] else ""), r["test"]["metres"], f" ({num(r['test']['km'], 1)} km, {r['test']['takes']} müdahale)", False) for r in rounds]
        if c.get("formula"):
            fo = c["formula"]
            chart.append(("elle kural (ağ yok)", fo["metres"], f" ({fo['km']:.2f} km, {fo['takes']} müdahale; aynı girdilerle, öğrenme olmadan)", True))
        if echo:
            chart.append(("otopilotun kendi cevabı", echo["metres"], f" ({echo['km']:.2f} km, {echo['takes']} müdahale; karşılaştırma için: güvenlik şoförü kendi cevabını da ara sıra geri alır; bir tur bunu şansla geçebilir)", True))
        parts.append("<h2>Turlar: müdahale başına metre</h2><p class='note'>Her tur aynı 16 test sürüşünde ölçüldü (5'er dakika; trafiği ve yayaları eğitimde hiç kullanılmadı, sokaklar aynı şehir; dakikada yaklaşık bir kez dur komutu verilir; göbek de modele bırakılır, 5. turdan önce onu hiç görmemişken bile). Büyük olan iyi. Tur 12 ve 13 bugünkü derlemeyle ölçüldü: araba artık gerçek boyunda, trafik ve otopilot değişti; eski çubuklarla farkı yalnız modelin farkı değildir. 9–11. turlar bu sürüşlerde ölçülmedi. Gri çubuklar karşılaştırma içindir.</p>" + bars(chart))
        names = sorted({n for r in rounds for n in r["test"]["reasons"]}, key=lambda n: -max(r["test"]["reasons"].get(n, 0) for r in rounds))
        head = "".join(f"<th class='n'>{rname(r["round"])}</th>" for r in rounds)
        body = "".join(f"<tr><td>{esc(TR.get(n, n))}</td>" + "".join(f"<td class='n'>{r['test']['reasons'].get(n, 0)}</td>" for r in rounds) + "</tr>" for n in names)
        body += "<tr><td>kaza (güvenlik şoförüne rağmen)</td>" + "".join(f"<td class='n'>{r['test']['crashes']}</td>" for r in rounds) + "</tr>"
        parts.append(f"<h2>Güvenlik şoförü neden müdahale etti</h2><p class='note'>Aynı 16 test sürüşünde, tur tur.</p><table><tr><th>Sebep</th>{head}</tr>{body}</table>")
        rows = ""
        for r in rounds:
            t, l = r.get("taught", {}), r.get("learn")
            learn = f"{num(l['km'], 1)} km, {l['takes']} müdahale" if l else "–"
            rows += (f"<tr><td>{rname(r["round"])}</td><td class='n'>{num(t.get('rows', 0))}</td><td class='n'>{num(t.get('model_rows', 0))}</td>"
                     + f"<td class='n'>{num(t.get('steer_miss', 0) * 57.3, 2)}°</td><td class='n'>{num(t.get('accel_miss', 0), 2)}</td><td class='n'>%{100 * t.get('brakes_caught', 0):.0f}</td><td class='n'>{learn}</td></tr>")
        parts.append("<h2>Her tur neyle öğretildi</h2><p class='note'>Tur 0 yalnızca otopilotun sürüşünü izledi. Sonraki her tur, bir önceki modelin kendi sürdüğü 160 dakikayı da gördü: model nereye gittiyse, otopilot orada ne yapardı (DAgger). Tur 5, 7 ve 8'e otopilotun yeni kayıtları da katıldı (göbek, arabanın kendini dururken ya da çizgiden geride bulduğu anlar). Kural değişince eski kayıtların ona uymayan satırları çıkarıldı. Hatalar, eğitime hiç girmeyen satırlarda ölçüldü.</p>"
                     "<table><tr><th>Tur</th><th class='n'>Toplam an</th><th class='n'>Modelin sürdüğü</th><th class='n'>Direksiyon hatası</th><th class='n'>Pedal hatası (m/s²)</th><th class='n'>Yakalanan fren</th><th class='n'>Öğrenirken sürdüğü</th></tr>" + rows + "</table>")
    fresh = c.get("fresh") or {}
    if fresh or c.get('untouched'):
        rows = "".join(f"<tr><td>tur {k}, güvenlik şoförüyle, seçim için ayrılan 32 sürüş</td><td class='n'>{num(v['km'], 1)} km</td><td class='n'>{v['takes']}</td><td class='n'>{num(v['metres'])} m</td><td class='n'>{v['crashes']}</td></tr>" for k, v in sorted(fresh.items()))
        for key, label in (("untouched", f"{rname(c.get('chosen', rounds[-1]['round']))}, güvenlik şoförüyle, hiç bakılmamış 32 sürüş"), ("untouched_old", "tur 12, aynı 32 sürüş"), ("untouched_echo", "otopilotun kendi cevabı, aynı 32 sürüş")):
            v = c.get(key)
            if v:
                rows += f"<tr><td>{label}</td><td class='n'>{num(v['km'], 1)} km</td><td class='n'>{v['takes']}</td><td class='n'>{num(v['metres'])} m</td><td class='n'>{v['crashes']}</td></tr>"
        parts.append("<h2>Sağlama</h2><p class='note'>16 sürüş az: 15 müdahale ile 18 müdahale arasındaki fark şans payının içinde. O yüzden son turlar eğitimde kullanılmamış 32 sürüşte bir daha ölçüldü, ve hangi turun modelinin kalacağına test sürüşlerine değil bunlara bakılarak karar verildi (13. tur için yukarıdaki «Seçim» bölümündeki ayrı 32 sürüşe). Aralarındaki farklar şans payının içinde: son turlar aynı sınıfta. Girdiler ve kurallar test sürüşlerindeki hatalara bakılarak seçildiği için seçilen model, hiç bakılmamış bir kümede (32 sürüş) bir kez ölçüldü: o günün en dürüst sayısı oydu (eski şehir, eski sayaç; bugünkü sayfanın başında). «Otopilotun kendi cevabı» iyi bir çıta değildir: saniyede 5 karar dönüşü tutamıyor, son kümedeki 45 müdahalesinin 39'u «dönüşten çıktı»; modelin onu geçmesi az şey söyler. Önceki kümeler (iki model için sürülen 32 sürüş dahil) kullanılmış sayılır.</p>"
                     f"<table class='wrap'><tr><th>Ölçüm</th><th class='n'>Yol</th><th class='n'>Müdahale</th><th class='n'>Müdahale başına</th><th class='n'>Kaza</th></tr>{rows}</table>")
    fi = c.get("first")
    if fi:
        def line(label, v):
            per = f"{num(v['km_per_fault'], 1)} km" if v["km_per_fault"] else "hata yok"
            return (f"<tr><td>{label}</td><td class='n'>{v['drives']}</td><td class='n'>{num(v['km'], 1)} km</td><td class='n'>{v['faulted']}</td>"
                    f"<td class='n'>{per}</td><td class='n'>{num(v['median_m'] / 1000, 1)} km</td></tr>")
        rows = line(f"{rname(c.get('chosen', rounds[-1]['round']))} modeli, tek başına", fi)
        if c.get("first_old"):
            rows += line("tur 12 modeli, aynı sürüşler", c["first_old"])
        if c.get("first_auto"):
            rows += line("otopilotun kendisi (her adımda), aynı sürüşler", c["first_auto"])
        kinds = ""
        for key, n in sorted(fi["faults"].items(), key=lambda kv: -kv[1]):
            what, _, part = key.partition("|")
            kinds += f"<tr><td>{esc('kaza' if what == 'crashed' else FAULT.get(what, what))}</td><td>{'öğretilmediği bölümde (siren)' if part else 'kendi bölümünde'}</td><td class='n'>{n}</td></tr>"
        parts.append("<h2>Tek başına: ilk ciddi hataya kadar (28 Aralık)</h2><p class='note' style='margin:10px 0'><b>Eski şehir, eski sayaç:</b> bu tabloda araba ve otobüse değme ölçülmedi. Yeni ölçüm sayfanın başında: 13h 280,6 km'de 6.</p><p class='note'>Güvenlik şoförü yok; her sürüş ilk ciddi hatada biter (kaza, kırmızıda geçmek, insana ya da hayvana değmek, "
                     "bir arabanın önüne çıkmak, DUR'da durmamak, önü boşken 20 sn kalkmamak) ya da 30 dakikada. Bu 48 sürüşe yalnızca bir kez, en sonda bakıldı. "
                     "Birkaç hatayla ölçülen bir sayı kabadır: 1 hata ile 2 hata arasındaki fark hiçbir şey kanıtlamaz. 360 km'de kaza görülmemesi, ancak «yaklaşık 120 km'de birden az» demektir.</p>"
                     f"<table class='wrap'><tr><th>Sürücü</th><th class='n'>Sürüş</th><th class='n'>Toplam yol</th><th class='n'>Hatayla biten</th><th class='n'>Ciddi hata başına</th><th class='n'>Ortanca sürüş</th></tr>{rows}</table>"
                     + (f"<table style='margin-top:14px'><tr><th>İlk ciddi hata</th><th>Nerede</th><th class='n'>Kaç sürüşte</th></tr>{kinds}</table>" if kinds else ""))
    rows = "".join(f"<tr><td>{esc(k)}</td><td class='n'>{span(idx)}</td><td>{esc(what)}: {esc(ex_)}</td></tr>" for k, what, idx, ex_ in KINDS)
    total = sum(span(idx) for _, _, idx, _ in KINDS)
    parts.append("<h2>Model neyi görüyor</h2><p class='note'>Girdilerin hepsi aynı türden değil. Son gruptakiler otopilotun kendi kurallarının sonucu: model oralarda kararı öğrenmez, verilen kararı uygulamayı öğrenir. "
                 "Karşılaştırma için: aynı girdilerle bir saatte elle yazılmış kural (ağ yok) yukarıdaki grafikte gri çubuk olarak duruyor.</p>"
                 f"<table class='wrap'><tr><th>Tür</th><th class='n'>Sayı</th><th>Ne</th></tr>{rows}<tr><td>Toplam</td><td class='n'>{total}</td><td></td></tr></table>")
    # The critic's condition: the model without the autopilot's own judgements, side by side with the one that has them.
    pair = [(n, drives(t)) for n, t in (("Otopilotun yargısı girdilerin içinde (tur 11)", "c11"), ("Otopilotun yargısı yok, geri kalan her şey aynı", "c11n"))]
    if all(d for _, d in pair):
        big = "".join(f"<td style='padding:14px 18px 14px 0'><div style='font-size:34px;font-weight:600;line-height:1.1'>{num(d['metres'])} m</div>"
                      f"<div>{esc(n)}</div><div class='note'>{d['takes']} müdahale, {num(d['km'], 1)} km, kaza {d['crashes']}</div></td>" for n, d in pair)
        parts.append("<h2>Bunun ne kadarı modelin kendi öğrendiği</h2><p class='note'>Müdahale başına metre; aynı dersler, aynı 32 sürüş, güvenlik şoförüyle. İki sayının arası, modelin otopilotun hazır "
                     "yargılarından aldığı paydır: bu yüzden bu modele «otopilotun kurallarını uygulayan sürücü» demek daha doğru.</p><table><tr>" + big + "</tr></table>")
    ex = c.get("exam", {})
    if ex:
        rows = ""
        for key, label in (("guarded", "Güvenlik şoförüyle"), ("alone", "Tek başına")):
            if key in ex:
                forms = ", ".join(f"{a:g} ({'geçti' if b.startswith('PASSED') else 'bazı istasyonları otopilot sürdü' if b.startswith('NOT A WHOLE') else 'tamamlanmadı' if b.startswith('NOT FINISHED') else 'kaldı'})" for a, b in ex[key]["forms"])
                taught = ex[key]["taught"]
                rows += f"<tr><td>{label}</td><td class='n'>{num(taught, 1) if taught is not None else '–'} / 100</td><td>{esc(forms)}</td></tr>"
        weak = ""
        st = ex.get("alone", {}).get("stations") or {}
        for k, v in st.items():
            if min(v["marks"]) < 10:
                marks = ", ".join(f"{m:g}" for m in v["marks"])
                weak += f"<tr><td>{k}. {esc(NAMES.get(k, ''))}{' (öğretilmedi)' if k == 7 else ''}</td><td>{marks}</td><td class='n'>{v['unfinished'] or '–'}</td></tr>"
        parts.append(f"<h2>Ehliyet sınavı (seçilen model)</h2><p class='note'>15 istasyonluk sınav: tek başına {len(ex.get('alone', {}).get('forms', []))} form, güvenlik şoförüyle {len(ex.get('guarded', {}).get('forms', []))} form. Ambulans modele öğretilmiyor (güvenlik şoförüyle girdiğinde orada otopilot sürer; puan o yüzden öğretilen 14 istasyon üzerinden de yazılır). Tek başına girdiğinde hepsi ona kalır: asıl sınav odur. Formlar (20–29) model için hiç kullanılmadı (otopilotun kendisi onlarla denenmişti). 27 Aralık 2026'da 11. istasyon zorlaştı (araba dönmeye başlayınca biri yola adım atıyor): daha önceki puanlar yeni sınavın puanı değildir. Bir arabaya 3 m/s²'den sert fren yaptırmak da artık sınavı bıraktırıyor.</p>"
                     f"<table><tr><th>Sürücü</th><th class='n'>Öğretilen istasyonlarda</th><th>Formlar (15 istasyonun tamamı, / 100)</th></tr>{rows}</table>"
                     + (f"<p class='note' style='margin-top:14px'>Tek başına tam puan alamadığı istasyonlar (her formdaki puanı, / 10):</p><table><tr><th>İstasyon</th><th>Puanlar</th><th class='n'>Bitiremediği form</th></tr>{weak}</table>" if weak else ""))
    return """<!DOCTYPE html>
<html lang="tr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>OctoDrive: sayılardan süren model</title>
<style>
:root { color-scheme: light; --surface: #ffffff; --panel: #f5f5f4; --text: #191919; --muted: #666666; --line: #e3e3e1; --series-1: #257de0; --ref: #b9b9b6; }
@media (prefers-color-scheme: dark) { :root { color-scheme: dark; --surface: #191919; --panel: #232323; --text: #efefef; --muted: #9c9c9c; --line: #333333; --series-1: #338ced; --ref: #555555; } }
body { margin: 0; background: var(--surface); color: var(--text); font: 15px/1.5 system-ui, "Segoe UI", sans-serif; }
main { max-width: 800px; margin: 0 auto; padding: 32px 20px 64px; }
h1 { font-size: 24px; margin: 0 0 4px; } h2 { font-size: 17px; margin: 36px 0 6px; }
.note { color: var(--muted); margin: 0 0 10px; }
.tiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); gap: 12px; margin-top: 20px; }
.tile { background: var(--panel); border-radius: 10px; padding: 14px 16px; }
.tile .k { color: var(--muted); font-size: 13px; } .tile .v { font-size: 34px; font-weight: 650; line-height: 1.2; } .tile .s { color: var(--muted); font-size: 13px; }
svg { width: 100%; height: auto; display: block; }
@media (max-width: 760px) { table { display: block; overflow-x: auto; } }
svg .bar { fill: var(--series-1); } svg .ref { fill: var(--ref); } svg .lab { fill: var(--muted); font-size: 14px; } svg .val { fill: var(--text); font-size: 14px; font-weight: 600; }
table { width: 100%; border-collapse: collapse; font-variant-numeric: tabular-nums; }
th, td { text-align: left; padding: 6px 8px; border-bottom: 1px solid var(--line); } td:first-child { white-space: nowrap; } table.wrap td:first-child { white-space: normal; } th { color: var(--muted); font-weight: 500; font-size: 13px; }
.n { text-align: right; }
code { background: var(--panel); padding: 1px 5px; border-radius: 4px; }
</style></head><body><main>
<h1>OctoDrive: sayılardan süren model</h1>
<table class="who"><caption>"Model sürüyor" ne demek</caption>
<tr><th>Model</th><td>gaz, fren, direksiyon</td></tr>
<tr><th>Rota kodu</th><td>hangi yoldan ve hangi şeritten gidileceği, ne zaman şerit değiştirileceği, dönüşün çizgisi</td></tr>
<tr><th>Otopilot</th><td>birinin yolundan çekilmek için geri gitmek; müdahale sayılmaz, ayrıca sayılır</td></tr></table>
<p class="note">Bütün sayılar oyunun koduyla, Unity'siz denemelerden: aynı trafik, aynı fizik kodu; oyunun içinde yalnız 95 saniyelik bir sürüş izlendi. Baştaki kutu, 14. ve 15. tur yeni şehirden (29 Aralık); 13. tur ve öncesi eski şehirden, orada ayrıca yazıyor. Model de otopilot da otobüsün arkasındaki aracı görüyor (yayaları görmüyor): gerçek bir arabada olmayan bir bilgi.</p>
<p class="note">Bu model kamera resmine bakmaz; arabanın algıladığını 81 sayı olarak alır (yolun kıvrımı, öndeki araç, ışık, levha, yayalar, dur komutu; her biri için ne kadar sert fren gerektiği) ve direksiyonla pedalı verir. Unity gerekmeden öğrenir ve denenir. Otopilot güvenlik şoförüdür: model yanlış yapınca direksiyonu alır, bu bir müdahale sayılır. Sayılar otopilotun kendi kurallarıyla hazırlanır; rota, şerit değiştirme kararı ve dönüşe ya da ana yola ne zaman çıkılacağı da simülasyonundur. Model bunları uygulamayı öğrenir: ne kadar gaz, ne kadar fren, ne kadar direksiyon. Siren şimdilik otopilotun işi.</p>
""" + "\n".join(parts) + "\n</main></body></html>\n"


if __name__ == "__main__":
    curve = gather()
    store = out / "curve.json"
    if curve["rounds"]:
        store.write_text(json.dumps(curve, indent=1), encoding="utf-8")
    elif store.exists():
        curve = json.loads(store.read_text(encoding="utf-8"))
    (out / "report.html").write_text(page(curve), encoding="utf-8")
    print("Wrote", out / "report.html")
