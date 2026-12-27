#!/bin/bash
# ./plan_retest.sh <build> <rounds>   the 16 test drives of rounds 0 .. rounds-1 driven again with this build, each
# round's model as it was taught, and their lines in train/planner/curve.txt replaced: for when the simulation, or
# what a model is given to drive, has changed since those rounds were measured (so the whole curve is on one footing).
gate() { while [ $(jobs -rp | wc -l) -ge $(cat .pjobs 2>/dev/null || echo ${PJOBS:-8}) ]; do sleep 2; done; }   # how many drives at once: PJOBS, or the number in the file .pjobs (read each time: change it while a run is going)
b=$1; R=$2; d=../../data/planner; m=../../train/planner
for k in $(seq 0 $((R - 1))); do
  rm -f $d/t${k}_*.log
  for i in $(seq 0 7); do
    seeds=$(seq -s, $((9001 + i * 2)) $((9002 + i * 2))); gate
    PLAN=drive PNET=$m/planner_$k.bytes ./$b/h.exe 5 $seeds > $d/t${k}_$i.log 2>&1 &
  done
  wait
  line="  test drives: $(cat $d/t${k}_*.log | awk '/^PLANSUM/ {km += $2; t += $3; own += $6; cr += $7; wheel += $4; guard += $5} END {printf "%.2f km, %d takeovers, %.0f m a takeover, at the wheel %.0f%%, crashes %d\n", km, t, (t > 0 ? km * 1000 / t : km * 1000), 100 * wheel / (wheel + guard + 0.001), cr}')"
  echo "round $k:$line"
  # (The first "test drives" line after "round k".)
  awk -v k="round $k" -v line="$line" '$0 == k {on = 1} on && /^  test drives:/ {print line; on = 0; next} {print}' $m/curve.txt > $m/curve.tmp && mv $m/curve.tmp $m/curve.txt
done
