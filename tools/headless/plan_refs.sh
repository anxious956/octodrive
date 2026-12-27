#!/bin/bash
# ./plan_refs.sh <build> [first seed=9001] [tag suffix]   what the test drives give without a trained model, for the
# report: echo (the autopilot's own answers: the ceiling of the measure), formula (a rule of thumb written by hand
# over the same inputs: what the inputs alone are worth) and none (no model: the floor). 16 drives of 5 minutes each.
gate() { while [ $(jobs -rp | wc -l) -ge $(cat .pjobs 2>/dev/null || echo ${PJOBS:-8}) ]; do sleep 2; done; }   # how many drives at once: PJOBS, or the number in the file .pjobs (read each time: change it while a run is going)
b=$1; first=${2:-9001}; x=$3; d=../../data/planner; mkdir -p $d
for mode in echo formula none; do
  rm -f $d/ref$mode${x}_*.log
  for i in $(seq 0 7); do
    gate; PLAN=$mode ./$b/h.exe 5 $((first + i * 2)),$((first + i * 2 + 1)) > $d/ref$mode${x}_$i.log 2>&1 &
  done
  wait
  echo "$mode: $(cat $d/ref$mode${x}_*.log | awk '/^PLANSUM/ {km += $2; t += $3; cr += $7} END {printf "%.2f km, %d takeovers, %.0f m a takeover, crashes %d", km, t, (t > 0 ? km * 1000 / t : km * 1000), cr}')"
  cat $d/ref$mode${x}_*.log | grep "PLAN drive" | sed 's/.*crashes [0-9]*; //' | tr ',' '\n' | sed 's/^ //' | awk 'NF > 1 {n = $NF; $NF = ""; a[$0] += n} END {for (k in a) printf "     %s%d\n", k, a[k]}' | sort
done
