#!/bin/bash
# ./plan_try.sh <build> <weights> [tag] [first seed] [seeds a run]   one model on the 16 test drives (5 minutes each,
# the autopilot as safety driver): metres per takeover and why. `9101 4`: the 32 drives kept for choosing between
# models (so the test drives are not what a model is picked on); `9701 4`: 32 more, to be looked at only at the end (9201 and 9501 are used).
b=$1; w=$2; tag=${3:-try}; first=${4:-9001}; per=${5:-2}; d=../../data/planner; rm -f $d/${tag}_*.log
for i in 0 1 2 3 4 5 6 7; do PLAN=drive PDBG=1 PNET=$w ./$b/h.exe 5 $(seq -s, $((first + per * i)) $((first + per * i + per - 1))) > $d/${tag}_$i.log 2>&1 & done; wait
cat $d/${tag}_*.log | awk '/^PLANSUM/ {km += $2; t += $3; cr += $7; wheel += $4; guard += $5} END {printf "%.2f km, %d takeovers, %.0f m a takeover, at the wheel %.0f%%, crashes %d\n", km, t, (t > 0 ? km * 1000 / t : km * 1000), 100 * wheel / (wheel + guard + 0.001), cr}'
cat $d/${tag}_*.log | grep "PLAN drive" | sed 's/.*crashes [0-9]*; //' | tr ',' '\n' | sed 's/^ //' | awk '{n=$NF; $NF=""; a[$0]+=n} END {for (k in a) printf "  %d %s\n", a[k], k}' | sort -rn
cat $d/${tag}_*.log | awk '/^LINE/ {k = $2; n[k] += $3; t[k] += $5; if (!(k in lo) || $7 + 0 < lo[k]) lo[k] = $7 + 0; if ($9 + 0 > hi[k]) hi[k] = $9 + 0; o[k] += $11} END {for (k in n) printf "stood at the line, %s: %d times, nose %.2f m short on average, %.2f to %.2f, over it %d\n", k, n[k], t[k] / n[k], lo[k], hi[k], o[k]}'
cat $d/${tag}_*.log | awk '/^EMPTYBRAKE/ {n += $2; a += $4; b += $6; c += $8} /^PLANSUM/ {km += $2} END {printf "braking for nothing (over 3 m/s2, nothing in the inputs): %d times, %.2f a km (in a turn %d, by a side road'"'"'s line %d, on a straight %d)\n", n, n / (km > 0 ? km : 1), a, b, c}'
cat $d/${tag}_*.log | awk '/^HELPS/ {n += $2; k += $4} /^PLANSUM/ {km += $2; t += $3} END {if (km <= 0) km = 1; printf "the autopilot backed up for it (not in the takeovers): %d times, %.2f a km; takeovers %.2f a km; after it, stood over 6 s with the way clear: %d\n", n, n / km, t / km, k}'
# The safety driver's last defence came with round 13: without its takeovers the figure stands beside the older rounds'.
cat $d/${tag}_*.log | awk '/^PLANSUM/ {km += $2; t += $3} /PLAN drive/ {n = split($0, p, /[;,]/); for (i = 1; i <= n; i++) if (p[i] ~ /about to hit/) h += $0 ? substr(p[i], match(p[i], /[0-9]+ *$/)) + 0 : 0} END {t -= h; printf "without the last defence (about to hit, %d): %d takeovers, %.0f m each\n", h, t, km * 1000 / (t > 0 ? t : 1)}'
echo "what the autopilot was braking for when the model was not:"
cat $d/${tag}_*.log | grep "CAUSE" | sed 's/ahead [-0-9.]* left [-0-9.]* v [-0-9.]* off [-0-9]* deg//' | sort | uniq -c | sort -rn | head -12
./kerbs.sh "drives" $d/${tag}_*.log
