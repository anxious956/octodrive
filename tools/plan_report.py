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
            exam[key] = {"taught": float(t.group(1)) if t else None, "forms": [[float(a), b.strip()] for a, b in TOTAL.findall(text)]}
    # The same 16 drives with no model at all, and with the autopilot's own answers standing in for one.
    # Fresh drives (32, never used for anything) for the last rounds, and the last model with no safety driver.
    fresh = {str(r["round"]): drives(f"v{r['round']}") for r in rounds if drives(f"v{r['round']}")}
    return {"rounds": rounds, "exam": exam, "none": drives("refnone"), "echo": drives("refecho"), "fresh": fresh,
            "alone": drives(f"alone{len(rounds) - 1}") if rounds else None,
            # A third set, not looked at until the inputs were settled: the last model, and the autopilot's own answers.
            "untouched": drives(f"w{len(rounds) - 1}") if rounds else None, "untouched_echo": drives("wecho")}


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
        first, last = rounds[0]["test"], rounds[-1]["test"]
        best = max(rounds, key=lambda r: r["test"]["metres"])
        rows_taught = rounds[-1].get("taught", {}).get("rows", 0)
        parts.append('<div class="tiles">'
                     f'<div class="tile"><div class="k">Müdahale başına yol (tur {rounds[-1]["round"]})</div><div class="v">{num(last["metres"])} m</div><div class="s">tur 0: {num(first["metres"])} m; en iyi: tur {best["round"]}, {num(best["test"]["metres"])} m</div></div>'
                     f'<div class="tile"><div class="k">Direksiyon modeldeydi</div><div class="v">%{last["share"]}</div><div class="s">kalanında güvenlik şoförü sürdü</div></div>'
                     f'<div class="tile"><div class="k">Öğrendiği sürüş</div><div class="v">{rows_taught / 5 / 60:.0f} dk</div><div class="s">{num(rows_taught)} an (saniyede 5), eğitimi {num(rounds[-1].get("taught", {}).get("seconds", 0))} sn</div></div>'
                     '</div>')
        none, echo = c.get("none"), c.get("echo")
        chart = [("model yok (düz, gazsız)", none["metres"], f" ({none['km']:.2f} km, {none['takes']} müdahale)", True)] if none else []
        chart += [(f"tur {r['round']}", r["test"]["metres"], f" ({num(r['test']['km'], 1)} km, {r['test']['takes']} müdahale)", False) for r in rounds]
        if echo:
            chart.append(("otopilotun kendi cevabı", echo["metres"], f" ({echo['km']:.2f} km, {echo['takes']} müdahale; bu ölçümün tavanı: güvenlik şoförü kendi cevabını da ara sıra geri alır)", True))
        parts.append("<h2>Turlar: müdahale başına metre</h2><p class='note'>Her tur aynı 16 test sürüşünde ölçüldü (5'er dakika; trafiği ve yayaları eğitimde hiç kullanılmadı, sokaklar aynı şehir). Büyük olan iyi. Gri çubuklar karşılaştırma içindir.</p>" + bars(chart))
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
        parts.append("<h2>Her tur neyle öğretildi</h2><p class='note'>Tur 0 yalnızca otopilotun sürüşünü izledi. Sonraki her tur, bir önceki modelin kendi sürdüğü 160 dakikayı da gördü: model nereye gittiyse, otopilot orada ne yapardı (DAgger). Hatalar, eğitime hiç girmeyen satırlarda ölçüldü.</p>"
                     "<table><tr><th>Tur</th><th class='n'>Toplam an</th><th class='n'>Modelin sürdüğü</th><th class='n'>Direksiyon hatası</th><th class='n'>Pedal hatası (m/s²)</th><th class='n'>Yakalanan fren</th><th class='n'>Öğrenirken sürdüğü</th></tr>" + rows + "</table>")
    fresh, alone = c.get("fresh") or {}, c.get("alone")
    if fresh or alone or c.get('untouched'):
        rows = "".join(f"<tr><td>tur {k}, güvenlik şoförüyle, 32 yeni sürüş</td><td class='n'>{num(v['km'], 1)} km</td><td class='n'>{v['takes']}</td><td class='n'>{num(v['metres'])} m</td><td class='n'>{v['crashes']}</td></tr>" for k, v in sorted(fresh.items()))
        for key, label in (("untouched", f"tur {rounds[-1]['round']}, güvenlik şoförüyle, hiç bakılmamış 32 sürüş"), ("untouched_echo", "otopilotun kendi cevabı, aynı 32 sürüş")):
            v = c.get(key)
            if v:
                rows += f"<tr><td>{label}</td><td class='n'>{num(v['km'], 1)} km</td><td class='n'>{v['takes']}</td><td class='n'>{num(v['metres'])} m</td><td class='n'>{v['crashes']}</td></tr>"
        if alone:
            rows += f"<tr><td>tur {rounds[-1]['round']}, tek başına (güvenlik şoförü yok), 16 test sürüşü</td><td class='n'>{num(alone['km'], 1)} km</td><td class='n'>–</td><td class='n'>–</td><td class='n'>{alone['crashes']}</td></tr>"
        parts.append("<h2>Sağlama</h2><p class='note'>16 sürüş az: 19 müdahale ile 25 müdahale arasındaki fark şans payının içinde. O yüzden son turlar eğitimde kullanılmamış 32 sürüşte bir daha ölçüldü. Girdiler test sürüşlerindeki hatalara bakılarak seçildiği için son model, o ana dek hiç bakılmamış üçüncü bir kümede de ölçüldü: en dürüst sayı odur. Son satır modelin tek başına sürüşü: kimse direksiyonu almaz, öğretilmediği yerlerde de (siren, DUR, göbek) kendi sürer.</p>"
                     f"<table class='wrap'><tr><th>Ölçüm</th><th class='n'>Yol</th><th class='n'>Müdahale</th><th class='n'>Müdahale başına</th><th class='n'>Kaza</th></tr>{rows}</table>")
    ex = c.get("exam", {})
    if ex:
        rows = ""
        for key, label in (("guarded", "Güvenlik şoförüyle"), ("alone", "Tek başına")):
            if key in ex:
                forms = ", ".join(f"{a:g} ({'geçti' if b.startswith('PASSED') else 'tam sınav değil' if b.startswith('NOT A WHOLE') else 'tamamlanmadı' if b.startswith('NOT FINISHED') else 'kaldı'})" for a, b in ex[key]["forms"])
                taught = ex[key]["taught"]
                rows += f"<tr><td>{label}</td><td class='n'>{num(taught, 1) if taught is not None else '–'} / 100</td><td>{esc(forms)}</td></tr>"
        parts.append("<h2>Ehliyet sınavı (son tur)</h2><p class='note'>15 istasyonluk sınavın 3 formu. DUR, göbek, ambulans ve dur komutu modele öğretilmiyor (oralarda otopilot sürer), o yüzden puan öğretilen istasyonlar üzerinden. Tek başına girdiğinde o istasyonlar da ona kalır ve dur komutunda ya da DUR levhasında durmadığı için sınavdan kalır; karşılaştırma: model yok 20, otopilotun kendi cevabı 96,5.</p>"
                     f"<table><tr><th>Sürücü</th><th class='n'>Öğretilen istasyonlarda</th><th>Formlar (15 istasyonun tamamı, / 100)</th></tr>{rows}</table>")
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
<p class="note">Bu model kamera resmine bakmaz; arabanın algıladığını 62 sayı olarak alır (yolun kıvrımı, öndeki araç, ışık, yayalar, ne kadar sert fren gerektiği) ve direksiyonla pedalı verir. Unity gerekmeden öğrenir ve denenir. Otopilot güvenlik şoförüdür: model yanlış yapınca direksiyonu alır, bu bir müdahale sayılır. Siren, DUR, YOL VER ve göbek şimdilik otopilotun işi.</p>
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
