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
    return {"km": round(km, 2), "takes": takes, "metres": round(km * 1000 / takes) if takes else round(km * 1000),
            "share": round(100 * wheel / (wheel + guard + 1e-3)), "crashes": crashes, "reasons": reasons}


# The 74 inputs by what they are: the critic's point is that a model fed the autopilot's own judgements is partly a
# copy of it, so the page says which inputs are which.
KINDS = [
    ("Gözlem", "sensörün verebileceği ham bilgi", "0-6, 10-20, 23, 27, 34, 62, 67",
     "yolun 5–16 m ilerideki kıvrımı, hız ve izin verilen hız, öndeki aracın uzaklığı ve hızı, yoldaki ve yola yakın yaya, çizgiye uzaklık, ışığın rengi, levha, geçide uzaklık, görüş, dur komutu"),
    ("Rota ve manevra", "simülasyonun kararı: nereye gidileceği, hangi dönüş, hangi şerit", "7-9, 28-33, 60",
     "dönüşte mi, hangi yana, dönüşe uzaklık, komut (sol / düz / sağ / şerit değiştir), hedefe uzaklık, dönmek için kaç saniyedir bekliyor"),
    ("Gözlemden hesap", "ham bilgiden sabit bir formülle", "35-54, 58, 59",
     "her engel için «durmak ne kadar sert fren ister» (v² / 2·mesafe) ve «tam önünde mi» (3 m içinde); dönüş ve göbek için hız fazlası"),
    ("Otopilotun yargısı", "otopilotun kendi kuralının sonucu, hazır verilir", "21, 22, 24-26, 55-57, 61, 63-66, 68-73",
     "kavşak dolu, kavşağın ötesinde yer yok, karşıdan gelen kaç saniye uzakta (otopilotun saydığı araçlar), dönüşten sonra yer yok, dönüşün geçidinde biri var, boş bırakılacak geçit, karşıdaki sola dönen önce geçer, çizgiyi geçmiş bekliyor, levhada bakmak için ilerleme, saniyesini durdu, direksiyonun gösterdiği yay boyunca gövdesi neye değecek, sarıda durmak için çok geç"),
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
            # Alone to the first serious fault, on 48 drives looked at once (9401-9448): the model kept, the autopilot's
            # answers in its place, and the autopilot itself.
            "first": firsts("f4m"), "first_echo": firsts("f4echo"), "first_auto": firsts("f4auto"),
            "chosen": chosen,
            # 32 drives with the safety driver that nothing was chosen on (9501-9532): the model kept, and the autopilot's answers.
            "untouched": drives(f"x{chosen}") if rounds else None, "untouched_echo": drives("xecho")}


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


def page(c):
    rounds, parts = c["rounds"], []
    if not rounds:
        parts.append("<p>Henüz sonuç yok: <code>tools/headless/plan_loop.sh</code> çalışınca burası dolar.</p>")
    else:
        kept = next((r for r in rounds if r["round"] == c.get("chosen")), rounds[-1])
        first, last = rounds[0]["test"], kept["test"]
        best = max(rounds, key=lambda r: r["test"]["metres"])
        rows_taught = kept.get("taught", {}).get("rows", 0)
        un, ue = c.get("untouched"), c.get("untouched_echo")   # the headline: the drives nothing was chosen on
        if un:
            tile = f'<div class="tile"><div class="k">Müdahale başına yol (tur {kept["round"]}, hiç bakılmamış 32 sürüş)</div><div class="v">{num(un["metres"])} m</div><div class="s">' + (f'otopilotun kendi cevabı: {num(ue["metres"])} m; ' if ue else "") + f'16 test sürüşünde {num(last["metres"])} m, tur 0: {num(first["metres"])} m</div></div>'
        else:
            tile = f'<div class="tile"><div class="k">Müdahale başına yol (tur {kept["round"]}, seçilen model)</div><div class="v">{num(last["metres"])} m</div><div class="s">tur 0: {num(first["metres"])} m; en iyi: tur {best["round"]}, {num(best["test"]["metres"])} m</div></div>'
        parts.append('<div class="tiles">'
                     + tile +
                     f'<div class="tile"><div class="k">Direksiyon modeldeydi</div><div class="v">%{last["share"]}</div><div class="s">kalanında güvenlik şoförü sürdü</div></div>'
                     f'<div class="tile"><div class="k">Öğrendiği sürüş</div><div class="v">{rows_taught / 5 / 60:.0f} dk</div><div class="s">{num(rows_taught)} an (saniyede 5), eğitimi {num(kept.get("taught", {}).get("seconds", 0))} sn</div></div>'
                     '</div>')
        none, echo = c.get("none"), c.get("echo")
        chart = [("model yok (düz, gazsız)", none["metres"], f" ({none['km']:.2f} km, {none['takes']} müdahale)", True)] if none else []
        chart += [(f"tur {r['round']}" + (" (seçilen)" if r is kept and r is not rounds[-1] else ""), r["test"]["metres"], f" ({num(r['test']['km'], 1)} km, {r['test']['takes']} müdahale)", False) for r in rounds]
        if c.get("formula"):
            fo = c["formula"]
            chart.append(("elle kural (ağ yok)", fo["metres"], f" ({fo['km']:.2f} km, {fo['takes']} müdahale; aynı girdilerle, öğrenme olmadan)", True))
        if echo:
            chart.append(("otopilotun kendi cevabı", echo["metres"], f" ({echo['km']:.2f} km, {echo['takes']} müdahale; karşılaştırma için: güvenlik şoförü kendi cevabını da ara sıra geri alır; bir tur bunu şansla geçebilir)", True))
        parts.append("<h2>Turlar: müdahale başına metre</h2><p class='note'>Her tur aynı 16 test sürüşünde ölçüldü (5'er dakika; trafiği ve yayaları eğitimde hiç kullanılmadı, sokaklar aynı şehir; dakikada yaklaşık bir kez dur komutu verilir; göbek de modele bırakılır, 5. turdan önce onu hiç görmemişken bile). Büyük olan iyi. Gri çubuklar karşılaştırma içindir.</p>" + bars(chart))
        names = sorted({n for r in rounds for n in r["test"]["reasons"]}, key=lambda n: -max(r["test"]["reasons"].get(n, 0) for r in rounds))
        head = "".join(f"<th class='n'>tur {r['round']}</th>" for r in rounds)
        body = "".join(f"<tr><td>{esc(TR.get(n, n))}</td>" + "".join(f"<td class='n'>{r['test']['reasons'].get(n, 0)}</td>" for r in rounds) + "</tr>" for n in names)
        body += "<tr><td>kaza (güvenlik şoförüne rağmen)</td>" + "".join(f"<td class='n'>{r['test']['crashes']}</td>" for r in rounds) + "</tr>"
        parts.append(f"<h2>Güvenlik şoförü neden müdahale etti</h2><p class='note'>Aynı 16 test sürüşünde, tur tur.</p><table><tr><th>Sebep</th>{head}</tr>{body}</table>")
        rows = ""
        for r in rounds:
            t, l = r.get("taught", {}), r.get("learn")
            learn = f"{num(l['km'], 1)} km, {l['takes']} müdahale" if l else "–"
            rows += (f"<tr><td>tur {r['round']}</td><td class='n'>{num(t.get('rows', 0))}</td><td class='n'>{num(t.get('model_rows', 0))}</td>"
                     + f"<td class='n'>{num(t.get('steer_miss', 0) * 57.3, 2)}°</td><td class='n'>{num(t.get('accel_miss', 0), 2)}</td><td class='n'>%{100 * t.get('brakes_caught', 0):.0f}</td><td class='n'>{learn}</td></tr>")
        parts.append("<h2>Her tur neyle öğretildi</h2><p class='note'>Tur 0 yalnızca otopilotun sürüşünü izledi. Sonraki her tur, bir önceki modelin kendi sürdüğü 160 dakikayı da gördü: model nereye gittiyse, otopilot orada ne yapardı (DAgger). Tur 5, 7 ve 8'e otopilotun yeni kayıtları da katıldı (göbek, arabanın kendini dururken ya da çizgiden geride bulduğu anlar). Kural değişince eski kayıtların ona uymayan satırları çıkarıldı. Hatalar, eğitime hiç girmeyen satırlarda ölçüldü.</p>"
                     "<table><tr><th>Tur</th><th class='n'>Toplam an</th><th class='n'>Modelin sürdüğü</th><th class='n'>Direksiyon hatası</th><th class='n'>Pedal hatası (m/s²)</th><th class='n'>Yakalanan fren</th><th class='n'>Öğrenirken sürdüğü</th></tr>" + rows + "</table>")
    fresh = c.get("fresh") or {}
    if fresh or c.get('untouched'):
        rows = "".join(f"<tr><td>tur {k}, güvenlik şoförüyle, seçim için ayrılan 32 sürüş</td><td class='n'>{num(v['km'], 1)} km</td><td class='n'>{v['takes']}</td><td class='n'>{num(v['metres'])} m</td><td class='n'>{v['crashes']}</td></tr>" for k, v in sorted(fresh.items()))
        for key, label in (("untouched", f"tur {c.get('chosen', rounds[-1]['round'])}, güvenlik şoförüyle, hiç bakılmamış 32 sürüş"), ("untouched_echo", "otopilotun kendi cevabı, aynı 32 sürüş")):
            v = c.get(key)
            if v:
                rows += f"<tr><td>{label}</td><td class='n'>{num(v['km'], 1)} km</td><td class='n'>{v['takes']}</td><td class='n'>{num(v['metres'])} m</td><td class='n'>{v['crashes']}</td></tr>"
        parts.append("<h2>Sağlama</h2><p class='note'>16 sürüş az: 15 müdahale ile 18 müdahale arasındaki fark şans payının içinde. O yüzden son turlar eğitimde kullanılmamış 32 sürüşte bir daha ölçüldü, ve hangi turun modelinin kalacağına test sürüşlerine değil bunlara bakılarak karar verildi. Aralarındaki farklar şans payının içinde: son turlar aynı sınıfta. Girdiler ve kurallar test sürüşlerindeki hatalara bakılarak seçildiği için seçilen model, hiç bakılmamış bir kümede (32 sürüş) bir kez ölçüldü: en dürüst sayı odur. Önceki kümeler (iki model için sürülen 32 sürüş dahil) kullanılmış sayılır.</p>"
                     f"<table class='wrap'><tr><th>Ölçüm</th><th class='n'>Yol</th><th class='n'>Müdahale</th><th class='n'>Müdahale başına</th><th class='n'>Kaza</th></tr>{rows}</table>")
    fi = c.get("first")
    if fi:
        def line(label, v):
            per = f"{num(v['km_per_fault'], 1)} km" if v["km_per_fault"] else "hata yok"
            return (f"<tr><td>{label}</td><td class='n'>{v['drives']}</td><td class='n'>{num(v['km'], 1)} km</td><td class='n'>{v['faulted']}</td>"
                    f"<td class='n'>{per}</td><td class='n'>{num(v['median_m'] / 1000, 1)} km</td></tr>")
        rows = line(f"tur {c.get('chosen', rounds[-1]['round'])} modeli, tek başına", fi)
        if c.get("first_echo"):
            rows += line("otopilotun kendi cevabı (saniyede 5), aynı sürüşler", c["first_echo"])
        if c.get("first_auto"):
            rows += line("otopilotun kendisi (her adımda), aynı sürüşler", c["first_auto"])
        kinds = ""
        for key, n in sorted(fi["faults"].items(), key=lambda kv: -kv[1]):
            what, _, part = key.partition("|")
            kinds += f"<tr><td>{esc('kaza' if what == 'crashed' else FAULT.get(what, what))}</td><td>{'öğretilmediği bölümde (siren)' if part else 'kendi bölümünde'}</td><td class='n'>{n}</td></tr>"
        parts.append("<h2>Tek başına: ilk ciddi hataya kadar</h2><p class='note'>Güvenlik şoförü yok; her sürüş ilk ciddi hatada biter (kaza, kırmızıda geçmek, insana ya da hayvana değmek, "
                     "bir arabanın önüne çıkmak, DUR'da durmamak, önü boşken 20 sn kalkmamak) ya da 30 dakikada. Bu 48 sürüşe yalnızca bir kez, en sonda bakıldı. "
                     "Birkaç hatayla ölçülen bir sayı kabadır: 3 hata ile 6 hata arasındaki fark bu kadar yolla kanıtlanamaz.</p>"
                     f"<table class='wrap'><tr><th>Sürücü</th><th class='n'>Sürüş</th><th class='n'>Toplam yol</th><th class='n'>Hatayla biten</th><th class='n'>Ciddi hata başına</th><th class='n'>Ortanca sürüş</th></tr>{rows}</table>"
                     + (f"<table style='margin-top:14px'><tr><th>İlk ciddi hata</th><th>Nerede</th><th class='n'>Kaç sürüşte</th></tr>{kinds}</table>" if kinds else ""))
    rows = "".join(f"<tr><td>{esc(k)}</td><td class='n'>{span(idx)}</td><td>{esc(what)}: {esc(ex_)}</td></tr>" for k, what, idx, ex_ in KINDS)
    total = sum(span(idx) for _, _, idx, _ in KINDS)
    parts.append("<h2>Model neyi görüyor</h2><p class='note'>Girdilerin hepsi aynı türden değil. Son gruptakiler otopilotun kendi kurallarının sonucu: model oralarda kararı öğrenmez, verilen kararı uygulamayı öğrenir. "
                 "Karşılaştırma için: aynı girdilerle bir saatte elle yazılmış kural (ağ yok) yukarıdaki grafikte gri çubuk olarak duruyor.</p>"
                 f"<table class='wrap'><tr><th>Tür</th><th class='n'>Sayı</th><th>Ne</th></tr>{rows}<tr><td>Toplam</td><td class='n'>{total}</td><td></td></tr></table>")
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
        parts.append(f"<h2>Ehliyet sınavı (seçilen model)</h2><p class='note'>15 istasyonluk sınav: tek başına {len(ex.get('alone', {}).get('forms', []))} form, güvenlik şoförüyle {len(ex.get('guarded', {}).get('forms', []))} form. Ambulans modele öğretilmiyor (güvenlik şoförüyle girdiğinde orada otopilot sürer; puan o yüzden öğretilen 14 istasyon üzerinden de yazılır). Tek başına girdiğinde hepsi ona kalır: asıl sınav odur. Formlar (10–19) model geliştirilirken hiç kullanılmadı.</p>"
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
svg .bar { fill: var(--series-1); } svg .ref { fill: var(--ref); } svg .lab { fill: var(--muted); font-size: 14px; } svg .val { fill: var(--text); font-size: 14px; font-weight: 600; }
table { width: 100%; border-collapse: collapse; font-variant-numeric: tabular-nums; }
th, td { text-align: left; padding: 6px 8px; border-bottom: 1px solid var(--line); } td:first-child { white-space: nowrap; } table.wrap td:first-child { white-space: normal; } th { color: var(--muted); font-weight: 500; font-size: 13px; }
.n { text-align: right; }
code { background: var(--panel); padding: 1px 5px; border-radius: 4px; }
</style></head><body><main>
<h1>OctoDrive: sayılardan süren model</h1>
<p class="note">Bu model kamera resmine bakmaz; arabanın algıladığını 74 sayı olarak alır (yolun kıvrımı, öndeki araç, ışık, levha, yayalar, dur komutu; her biri için ne kadar sert fren gerektiği) ve direksiyonla pedalı verir. Unity gerekmeden öğrenir ve denenir. Otopilot güvenlik şoförüdür: model yanlış yapınca direksiyonu alır, bu bir müdahale sayılır. Sayılar otopilotun kendi kurallarıyla hazırlanır; rota, şerit değiştirme kararı ve dönüşe ya da ana yola ne zaman çıkılacağı da simülasyonundur. Model bunları uygulamayı öğrenir: ne kadar gaz, ne kadar fren, ne kadar direksiyon. Siren şimdilik otopilotun işi.</p>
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
