#!/bin/bash
# ./plan_try.sh <build> <weights> [tag]   one model on the 16 test drives (5 minutes each, the autopilot as safety
# driver): metres per takeover and why
b=$1; w=$2; tag=${3:-try}; d=../../data/planner; rm -f $d/${tag}_*.log
for i in 0 1 2 3 4 5 6 7; do PLAN=drive PDBG=1 PNET=$w ./$b/h.exe 5 $((9001 + 2 * i)),$((9002 + 2 * i)) > $d/${tag}_$i.log 2>&1 & done; wait
cat $d/${tag}_*.log | awk '/^PLANSUM/ {km += $2; t += $3; cr += $7; wheel += $4; guard += $5} END {printf "%.2f km, %d takeovers, %.0f m a takeover, at the wheel %.0f%%, crashes %d\n", km, t, (t > 0 ? km * 1000 / t : km * 1000), 100 * wheel / (wheel + guard + 0.001), cr}'
cat $d/${tag}_*.log | grep "PLAN drive" | sed 's/.*crashes [0-9]*; //' | tr ',' '\n' | sed 's/^ //' | awk '{n=$NF; $NF=""; a[$0]+=n} END {for (k in a) printf "  %d %s\n", a[k], k}' | sort -rn
echo "what the autopilot was braking for when the model was not:"
cat $d/${tag}_*.log | grep "CAUSE" | sed 's/ahead [-0-9.]* left [-0-9.]* v [-0-9.]* off [-0-9]* deg//' | sort | uniq -c | sort -rn | head -12
