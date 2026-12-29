#!/bin/bash
# ./full_fast.sh <build> [out file]   the regression (full.sh) in pieces run side by side: the 40 drives by day, 20 at night and 20
# in rain in eight runs of ten (up to 4e8ff63: 40 in night rain, which the game does not have, seeing as far as by day), the tests of single things beside them. 
# At most .pjobs (or PJOBS, 8) at once.
B=$1; O=${2:-final${B#out}.txt}; T=$(mktemp -d)
gate() { while [ $(jobs -rp | wc -l) -ge $(cat .pjobs 2>/dev/null || echo ${PJOBS:-8}) ]; do sleep 1; done; }
for M in DAY NIGHT RAIN; do
  case $M in DAY) E="A=1"; F=101; C="0 1 2 3";; NIGHT) E="NIGHT=1"; F=141; C="0 1";; RAIN) E="RAIN=1"; F=161; C="0 1";; esac   # (Seeds of their own: with the day's, 17 of the 40 were the same drive twice.)
  for c in $C; do gate; env $E ./$B/h.exe 5 $(seq -s, $((F + c * 10)) $((F + 9 + c * 10))) > $T/$M.$c 2>&1 & done
done
one() { gate; env $2 ./$B/h.exe 1 1 > $T/$1 2>&1 & }
n=0; for q in 11,2024,5 21,22,23 24,25,26; do n=$((n + 1)); one animal_day.$n "ANIMALTEST=1 SEEDS=$q"; one animal_nr.$n "ANIMALTEST=1 NIGHT=1 RAIN=1 SEEDS=$q"; one bus.$n "BUSTEST=1 SEEDS=$q"; done; one dur DURTEST=1; one dur_rain "DURTEST=1 RAIN=1"; one dur_truth "DURTEST=1 TRUTH=1"
one ev EVTEST=1; one evj "EVTEST=1 EVJ=1"; one courtesy COURTESYTEST=1; one round ROUNDTEST=1; one round_night "ROUNDTEST=1 NIGHT=1"
for f in 100 150 51000 73000; do one yield_$f "DURTEST=1 YIELDRUNS=50,$f"; done
wait
{
for M in DAY NIGHT RAIN; do
  cat $T/$M.? > $T/$M
  echo "== $M runs $(grep -c '^seed' $T/$M) bad $(grep '^seed' $T/$M | grep -vc 'crashes 0 touches 0 red 0')"; grep -E "CRASH|TOUCH|RED t|STUCK" $T/$M | cut -c1-240 | head -8
  grep -o "longest stop [0-9]* s" $T/$M | awk '{s += $3; if ($3 > m) m = $3} END {printf "longest stop %d s%s, a drive on average %.1f s\n", m, (m > 90 ? " (TOO LONG: over 90)" : ""), s / NR}'
  # Any vehicle at the head of a queue for a minute and a half (P.cs, the lock watch): two waiting for each other, as like as not.
  echo "locks in the traffic: $(grep -c '^LOCK' $T/$M)$([ $(grep -c '^LOCK' $T/$M) -gt 0 ] && echo ' RED') (20 s of its own green, or 90 s at a side road nobody drives through); held 8 to 20 s and then on by itself: $(grep '^HELD' $T/$M | wc -l) (68bf6a4 had 6 in the 80 drives, 10.5 s at most)"; grep '^LOCK' $T/$M | cut -c1-230 | head -6; grep '^WAITED' $T/$M | sed 's/^/  long wait at a busy road: /' | cut -c1-200 | head -4
  # Three minutes at a side road with traffic going by: no lock, but no place to wait either. (Counted apart since 29 Dec: drive 122 of the new city was the first.)
  sv=$(grep -c '^STARVED' $T/$M); echo "starved at a busy road (3 min): $sv$([ $sv -gt 1 ] && echo ' RED')"; grep '^STARVED' $T/$M | cut -c1-200 | head -4
  # Every stand of over half a minute: how many, how long in all, and the longest (which drive, where, behind what).
  awk '/^STOOD/ {n++; t += $3} END {printf "stands over 30 s: %d, %d s in all\n", n, t}' $T/$M; grep '^STOOD' $T/$M | sort -k3 -n -r | head -4 | cut -c1-230
  awk '/^seed/ {km += $0 ~ /driven/ ? substr($0, index($0, "driven") + 7) + 0 : 0} END {printf "driven %.1f km\n", km}' $T/$M
  awk '/limits/ {split($0, b, "DUR run "); dr += b[2] + 0; split($0, d, "priority run "); pr += d[2] + 0; split($0, a, "mean moving "); mv += a[2] + 0; n++} END {printf "DUR runs %d, priority runs %d%s, mean moving %.1f km/h\n", dr, pr, (dr + pr > 0 ? " RED" : ""), mv / n}' $T/$M
  echo "about to hit something and not braking hard: $(grep 'BLIND [0-9]' $T/$M | awk '{n += $2} END {print n + 0}') times"; grep 'BLIND [0-9]' $T/$M | cut -c1-200 | head -5
  grep -o "roundabout: ego in [0-9]* run [0-9]*, traffic in [0-9]*, overlaps [0-9]*" $T/$M | awk '{e += $4; r += $6; t += $9; o += $11} END {print "round ego in", e, "runs", r, "traffic in", t, "overlaps", o}'
done
for f in animal_day animal_nr bus; do cat $T/$f.? > $T/$f; done
for f in animal_day animal_nr; do echo "$f: $(grep -c 'animal test' $T/$f) triggered, $(grep 'animal test' $T/$f | grep -vc 'crashes 0') with a crash, $(grep -c 'animal touch' $T/$f) more touched"; done
echo "bus test clean $(grep 'bus test' $T/bus | grep -c 'crashes 0 ,.*touches 0 ')/$(grep -c 'bus test' $T/bus)"
for f in dur dur_rain dur_truth; do echo "$f: $(grep 'DUR test' $T/$f)"; done
for f in ev evj; do echo "$f: $(grep 'EV test' $T/$f)"; done
grep "courtesy test" $T/courtesy
for f in round round_night; do echo "$f: $(grep -i 'round test' $T/$f)"; done
cat $T/yield_* | grep "DUR test" | awk '{n += $3; t += $5; split($0, p, "priority runs "); pr += p[2] + 0; split($0, w, "waited mean "); s += w[2] + 0} END {printf "YOL VER crossed %d times: not through in a minute %d (%.1f%%)%s, out in front of a car %d%s, waited %.1f s\n", n, n - t, 100 * (n - t) / n, (100 * (n - t) / n > 5 ? " RED: over 5%" : ""), pr, (pr > 0 ? " RED" : ""), s / NR}'
./kerbs.sh "drives and single tests" $(ls $T/* | grep -vE '/(DAY|NIGHT|RAIN|animal_day|animal_nr|bus)$')
} > $O; rm -rf $T
./locks.sh $B >> $O   # two that would each let the other go (RED if they stand)
./staged.sh $B auto >> $O   # a car over its red light, one ahead stopping dead, people at the roundabout's exits (RED)
./turns.sh $B auto >> $O   # turns with someone put on the crossing they end over (RED if one there in time is touched)
cat $O
