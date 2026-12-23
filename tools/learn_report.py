"""The learning loop's results on one page: how far each generation of the model drives between takeovers,
why the safety driver took over, and the driving exam's report cards.

    python tools/learn_report.py [train/out-unity]      -> train/out-unity/report.html

Reads gen1.txt, gen2.txt, ... (ModelEval.Run) and exam-*.txt (ModelEval.Exam) as the loop wrote them.
"""
import html
import re
import sys
from pathlib import Path

out = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parent.parent / "train" / "out-unity")

ALL = re.compile(r"ALL: ([\d.]+) km by the model, (\d+) takeovers = (\d+) m a takeover; the model had the wheel (\d+)% of the time; crashes (\d+); reasons: ?(.*)")
SEED = re.compile(r"seed (\d+) (\w+): model drove ([\d.]+) km \((\d+)% of the time\), (\d+) takeovers \((.*?)\), crashes (\d+)")
STATION = re.compile(r"^\s*(\d+)\s{2}(.+?)\s{2,}(?:([\d.]+) / 10\s+(\d+) s(.*)|not driven)\s*$")
FAULT = re.compile(r"^\s+(fails the exam|-[\d.]+): (.*)$")
TOTAL = re.compile(r"^\s+([\d.]+) / 100\s+(PASSED|FAILED.*|NOT FINISHED.*|NOT A WHOLE EXAM.*)$")
TAUGHT = re.compile(r"([\d.]+) / 100 on the (\d+) stations|on the (\d+) stations it was taught: ([\d.]+) / 100")
EVENTS = re.compile(r"done without a takeover: (.*?); takeovers for no answer from the model: (\d+)")

MOODS = {"Day": "gündüz", "Night": "gece", "Rain": "yağmur", "Sunset": "gün batımı"}


def gens():
    found = []
    files = sorted(out.glob("gen*.txt"), key=lambda p: int(re.sub(r"\D", "", p.stem) or 0))
    base = out / "baseline.txt"  # no model at all: the wheel straight, no pedal
    for f in ([base] if base.exists() else []) + files:
        text = f.read_text(encoding="utf-8-sig", errors="replace")
        m = ALL.search(text)
        if not m:
            continue
        reasons = {}
        for part in m.group(6).split(","):
            part = part.strip()
            if part:
                name, _, n = part.rpartition(" ")
                reasons[name] = int(n)
        seeds = [dict(seed=s[0], mood=MOODS.get(s[1], s[1]), km=float(s[2]), share=int(s[3]), takes=int(s[4]), crashes=int(s[6]))
                 for s in SEED.findall(text)]
        ev = EVENTS.search(text)
        found.append(dict(events=ev.group(1) if ev else "", silent=int(ev.group(2)) if ev else 0, name="taban" if f == base else f.stem, base=f == base, km=float(m.group(1)), takes=int(m.group(2)), metres=int(m.group(3)),
                          share=int(m.group(4)), crashes=int(m.group(5)), reasons=reasons, seeds=seeds))
    return found


def exams():
    cards = []
    for f in sorted(out.glob("exam-*.txt")):
        card = None
        for line in f.read_text(encoding="utf-8-sig", errors="replace").splitlines():
            if line.startswith("DRIVING EXAM:"):
                card = dict(who=line.split(":", 1)[1].strip(), stations=[], total=None, verdict="")
                cards.append(card)
                continue
            if card is None:
                continue
            m = STATION.match(line)
            if m:
                card["stations"].append(dict(name=m.group(2).strip(), points=m.group(3), seconds=m.group(4),
                                             note=(m.group(5) or "").strip(), faults=[]))
                continue
            m = FAULT.match(line)
            if m and card["stations"]:
                card["stations"][-1]["faults"].append((m.group(1), m.group(2)))
                continue
            m = TOTAL.match(line)
            if m:
                card["total"], card["verdict"] = m.group(1), m.group(2)
    return cards


def esc(x):
    return html.escape(str(x))


def bars(gs):
    """Metres a takeover by generation: one series, a bar a generation, the value at its end."""
    top = max(g["metres"] for g in gs) or 1
    rows = []
    for i, g in enumerate(gs):
        w = max(2, round(560 * g["metres"] / top))
        y = 12 + i * 44
        rows.append(f'<text x="0" y="{y + 19}" class="lab">{esc(g["name"])}</text>'
                    f'<path d="M70 {y} h{w - 4} a4 4 0 0 1 4 4 v20 a4 4 0 0 1 -4 4 h-{w - 4} z" class="bar"><title>{esc(g["name"])}: müdahale başına {g["metres"]} m ({g["km"]:.2f} km, {g["takes"]} müdahale)</title></path>'
                    f'<text x="{78 + w}" y="{y + 19}" class="val">{g["metres"]} m</text>')
    h = 12 + len(gs) * 44
    return f'<svg viewBox="0 0 720 {h}" role="img" aria-label="Nesillere göre müdahale başına metre">{"".join(rows)}</svg>'


def page():
    gs, cards = gens(), exams()
    parts = []
    if not gs and not cards:
        parts.append("<p>Henüz sonuç yok: <code>tools\\learn_loop.ps1</code> çalışınca burası dolar.</p>")
    if gs:
        last, first = gs[-1], gs[0]
        change = f"{first['name']}: {first['metres']} m" if len(gs) > 1 else "ilk nesil"
        if first.get("base"):
            change = f"taban (modelsiz, düz ve gazsız): {first['metres']} m"
        parts.append('<div class="tiles">'
                     f'<div class="tile"><div class="k">Müdahale başına yol ({esc(last["name"])})</div><div class="v">{last["metres"]} m</div><div class="s">{esc(change)}</div></div>'
                     f'<div class="tile"><div class="k">Direksiyon modeldeydi</div><div class="v">%{last["share"]}</div><div class="s">kalanında güvenlik şoförü sürdü</div></div>'
                     f'<div class="tile"><div class="k">Modelin sürdüğü yol</div><div class="v">{last["km"]:.2f} km</div><div class="s">{last["takes"]} müdahale, {last["crashes"]} kaza</div></div>'
                     '</div>')
        parts.append("<h2>Nesiller: müdahale başına metre</h2><p class='note'>Modelin hiç görmediği trafik ve rotalarda (sokaklar aynı şehir). Büyük olan iyi. “taban”: model yok, direksiyon düz, gaz yok; model bunu geçmiyorsa öğrenmemiştir.</p>" + bars(gs))
        names = sorted({r for g in gs for r in g["reasons"]}, key=lambda r: -max(g["reasons"].get(r, 0) for g in gs))
        head = "".join(f"<th class='n'>{esc(g['name'])}</th>" for g in gs)
        body = "".join(f"<tr><td>{esc(r)}</td>" + "".join(f"<td class='n'>{g['reasons'].get(r, 0)}</td>" for g in gs) + "</tr>" for r in names)
        parts.append(f"<h2>Güvenlik şoförü neden müdahale etti</h2><table><tr><th>Sebep</th>{head}</tr>{body}</table>")
        TR = {"turn left": "sola dönüş", "turn right": "sağa dönüş", "lane to the left": "sola şerit", "lane to the right": "sağa şerit"}
        evrows = ""
        for g in gs:
            if not g.get("events"):
                continue
            cells = []
            for part in g["events"].split(","):
                name, _, frac = part.strip().rpartition(" ")
                cells.append(f"{TR.get(name, name)} {frac}")
            evrows += f"<tr><td>{esc(g['name'])}</td><td>{esc(', '.join(cells))}</td><td class='n'>{g['silent']}</td></tr>"
        if evrows:
            parts.append("<h2>İstenen iş, müdahalesiz kaç kez yapıldı</h2><p class='note'>Metre sayısı çoğunlukla düz yolu ölçer; dönüşler ve şerit değiştirmeler burada ayrı sayılır.</p>"
                         f"<table><tr><th>Nesil</th><th>Müdahalesiz / toplam</th><th class='n'>Model cevap vermedi</th></tr>{evrows}</table>")
        rows = "".join(f"<tr><td>{esc(g['name'])}</td><td>{esc(s['seed'])}</td><td>{esc(s['mood'])}</td><td class='n'>{s['km']:.2f}</td><td class='n'>%{s['share']}</td><td class='n'>{s['takes']}</td><td class='n'>{s['crashes']}</td></tr>"
                       for g in gs for s in g["seeds"])
        parts.append("<h2>Sürüş sürüş</h2><table><tr><th>Nesil</th><th>Sürüş</th><th>Hava</th><th class='n'>km</th><th class='n'>Model sürdü</th><th class='n'>Müdahale</th><th class='n'>Kaza</th></tr>" + rows + "</table>")
    # The same stations, driver by driver: mean points over each one's forms.
    WHO = [("the autopilot", "Otopilot"), ("no model", "Modelsiz (taban)"),
           ("the trained model with its safety driver", "Model + güvenlik şoförü"), ("the trained model, alone", "Model, tek başına")]
    cols = []
    for key, label in WHO:
        mine = [c for c in cards if c["who"].startswith(key)]
        if mine:
            cols.append((label, mine))
    if len(cols) > 1:
        names = max((c["stations"] for _, mine in cols for c in mine), key=len)
        head = "".join(f"<th class='n'>{esc(label)}</th>" for label, _ in cols)
        rows = ""
        for i, st in enumerate(names):
            cells = ""
            for _, mine in cols:
                got = [c["stations"][i] for c in mine if i < len(c["stations"])]
                pts = [0.0 if "FAILED HERE" in g["note"] else float(g["points"]) for g in got if g["points"] is not None]
                if not pts:
                    cells += "<td class='n'>–</td>"
                elif all("FAILED HERE" in g["note"] for g in got):
                    cells += "<td class='n'>✕</td>"
                else:
                    star = "*" if any("not taught yet" in g["note"] for g in got) else ""
                    cells += f"<td class='n'>{sum(pts) / len(pts):.1f}{star}</td>"
            rows += f"<tr><td>{i + 1}. {esc(st['name'])}</td>{cells}</tr>"
        cells = ""
        for _, mine in cols:
            tot = [float(c["total"]) for c in mine if c["total"] is not None]
            ok = sum(1 for c in mine if c["verdict"].startswith("PASSED"))
            cells += f"<td class='n'><b>{sum(tot) / len(tot):.0f}</b> · {ok}/{len(mine)} geçti</td>" if tot else "<td class='n'>–</td>"
        rows += f"<tr><td><b>100 üzerinden</b></td>{cells}</tr>"
        parts.append("<h2>Ehliyet sınavı: kim kaç aldı</h2><p class='note'>İstasyon başına 10 puan, her sürücünün formlarının ortalaması. ✕: her formda sınavı bitiren hata. "
                     "“Modelsiz” sütunu sınavın bedavaya verdiğidir; model onu geçmiyorsa öğrenmemiştir. "
                     "* modele henüz öğretilmedi: o istasyonun kendine ait kısmını otopilot sürdü.</p>"
                     f"<table><tr><th>İstasyon</th>{head}</tr>{rows}</table>")
    for c in cards:
        rows = ""
        for i, st in enumerate(c["stations"]):
            score = "sürülmedi" if st["points"] is None else f"{st['points']} / 10"
            if "FAILED HERE" in st["note"]:
                score = "✕ burada kaldı"
            elif "not finished" in st["note"]:
                score += " (bitmedi)"
            if "not taught yet" in st["note"]:
                score += " · öğretilmedi"
            rows += f"<tr><td>{i + 1}. {esc(st['name'])}</td><td class='n'>{esc(score)}</td><td class='n'>{esc(st['seconds'] or '')}{' sn' if st['seconds'] else ''}</td></tr>"
            for kind, what in st["faults"]:
                rows += f"<tr class='fault'><td colspan='3'>{'✕ sınavı bitirir' if kind.startswith('fails') else esc(kind)}: {esc(what)}</td></tr>"
        v = c["verdict"]
        verdict = ("geçti" if v.startswith("PASSED") else "tamamlanmadı" if v.startswith("NOT FINISHED")
                   else "tam sınav değil" if v.startswith("NOT A WHOLE") else "kaldı")
        mark = "✓" if verdict == "geçti" else "✕" if verdict == "kaldı" else "–"
        result = f"{mark} {esc(c['total'])} / 100, {verdict}" if c["total"] is not None else "yarım kaldı"
        t = TAUGHT.search(v)
        if t:
            pts, n = (t.group(1), t.group(2)) if t.group(1) else (t.group(4), t.group(3))
            result += f". Modele öğretilen {n} istasyonda: {esc(pts)} / 100 (kalanı henüz öğretilmedi: DUR, göbek, ambulans, dur komutu; oralarda otopilot sürdü)"
        parts.append(f"<h2>Ehliyet sınavı: {esc(c['who'])}</h2><p class='note'>{result}</p>"
                     f"<table><tr><th>İstasyon</th><th class='n'>Puan</th><th class='n'>Süre</th></tr>{rows}</table>")
    return """<!DOCTYPE html>
<html lang="tr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>OctoDrive: öğrenme raporu</title>
<style>
:root { color-scheme: light; --surface: #ffffff; --panel: #f5f5f4; --text: #191919; --muted: #666666; --line: #e3e3e1; --series-1: #257de0; }
@media (prefers-color-scheme: dark) { :root { color-scheme: dark; --surface: #191919; --panel: #232323; --text: #efefef; --muted: #9c9c9c; --line: #333333; --series-1: #338ced; } }
body { margin: 0; background: var(--surface); color: var(--text); font: 15px/1.5 system-ui, "Segoe UI", sans-serif; }
main { max-width: 760px; margin: 0 auto; padding: 32px 20px 64px; }
h1 { font-size: 24px; margin: 0 0 4px; } h2 { font-size: 17px; margin: 36px 0 6px; }
.note { color: var(--muted); margin: 0 0 10px; }
.tiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); gap: 12px; margin-top: 20px; }
.tile { background: var(--panel); border-radius: 10px; padding: 14px 16px; }
.tile .k { color: var(--muted); font-size: 13px; } .tile .v { font-size: 34px; font-weight: 650; line-height: 1.2; } .tile .s { color: var(--muted); font-size: 13px; }
svg { width: 100%; height: auto; display: block; }
svg .bar { fill: var(--series-1); } svg .lab { fill: var(--muted); font-size: 14px; } svg .val { fill: var(--text); font-size: 14px; font-weight: 600; }
table { width: 100%; border-collapse: collapse; font-variant-numeric: tabular-nums; }
th, td { text-align: left; padding: 6px 8px; border-bottom: 1px solid var(--line); } th { color: var(--muted); font-weight: 500; font-size: 13px; }
.n { text-align: right; } tr.fault td { color: var(--muted); font-size: 13px; padding-left: 28px; border-bottom: 0; }
code { background: var(--panel); padding: 1px 5px; border-radius: 4px; }
</style></head><body><main>
<h1>OctoDrive: öğrenme raporu</h1>
<p class="note">Model şehirde sürer, otopilot güvenlik şoförüdür. Test sürüşlerinin trafiği ve rotaları eğitimde hiç kullanılmadı. Siren, DUR, YOL VER ve göbek şimdilik otopilotun işi: müdahale sayılmaz, modelin süresine de yazılmaz.</p>
""" + "\n".join(parts) + "\n</main></body></html>\n"


if __name__ == "__main__":
    target = out / "report.html"
    target.write_text(page(), encoding="utf-8")
    print("Wrote", target)
