#!/bin/bash
# ./plan_loop.sh <build> [rounds] [from]   the learning loop for the planner model, without Unity:
#   0. the autopilot drives and is recorded (160 minutes; kept if already there)
#   then, each round: a model is taught on all the rows so far (train/train_planner.py); it is tried in traffic and on
#   routes it has never driven (the streets are the same city; 16 drives of 5 minutes, the autopilot as safety
#   driver: metres per takeover); and it
#   drives 160 minutes more with the safety driver, where what it saw and what the autopilot would have done are
#   recorded, so the next round learns from where this one went wrong.
#   At the end the last model takes the driving exam (3 forms), with the safety driver and alone.
# `from`: go on from that round with what is there (the rows, the curve, the model of the round before; any further
# recordings of the autopilot, data/planner/r1_*.bin and so on, are taught from too).
# (r0 to r2 and d0 to d6 were recorded before the autopilot followed a car ahead while in a turn: the trainer leaves
# their rows of that kind out, --old.)
# The curve goes to train/planner/curve.txt, the models to train/planner/planner_<round>.bytes, the last one also
# to train/planner/planner.bytes.
b=$1; R=${2:-5}; F=${3:-0}; d=../../data/planner; m=../../train/planner; mkdir -p $d $m
gate() { while [ $(jobs -rp | wc -l) -ge $(cat .pjobs 2>/dev/null || echo ${PJOBS:-8}) ]; do sleep 2; done; }   # how many drives at once: PJOBS, or the number in the file .pjobs (read each time: change it while a run is going)
drive() { # tag, first seed, runs, seeds a run, minutes, weights, record?
  rm -f $d/$1_*.log; [ -n "$7" ] && rm -f $d/$1_*.bin
  for i in $(seq 0 $(($3 - 1))); do
    seeds=$(seq -s, $(($2 + i * $4)) $(($2 + i * $4 + $4 - 1)))
    gate
    if [ -n "$7" ]; then PLAN=drive PNET=$6 POUT=$d/$1_$i.bin ./$b/h.exe $5 $seeds > $d/$1_$i.log 2>&1 &
    else PLAN=drive PNET=$6 ./$b/h.exe $5 $seeds > $d/$1_$i.log 2>&1 & fi
  done
  wait
  cat $d/$1_*.log | awk '/^PLANSUM/ {km += $2; t += $3; own += $6; cr += $7; wheel += $4; guard += $5} END {printf "%.2f km, %d takeovers, %.0f m a takeover, at the wheel %.0f%%, crashes %d\n", km, t, (t > 0 ? km * 1000 / t : km * 1000), 100 * wheel / (wheel + guard + 0.001), cr}'
}
[ -f $d/r0_0.bin ] || ./plan_record.sh $b r0 1001 8 5 4
[ $F -gt 0 ] || : > $m/curve.txt
[ $F -gt 0 ] && { rm -f $d/d$((F - 1))_*.bin; echo "  while learning: $(drive d$((F - 1)) $((2001 + (F - 1) * 100)) 8 5 4 $m/planner_$((F - 1)).bytes rec)" | tee -a $m/curve.txt; }
for k in $(seq $F $((R - 1))); do
  echo "round $k" | tee -a $m/curve.txt
  python ../../train/train_planner.py --data "$d/r[0-9]*_*.bin" "$d/d[0-9]*_*.bin" --old "$d/r[0-2]_*.bin" "$d/d[0-6]_*.bin" --out $m/planner_$k.bytes | tail -2 | tee -a $m/curve.txt
  echo "  test drives: $(drive t$k 9001 8 2 5 $m/planner_$k.bytes)" | tee -a $m/curve.txt
  [ $k -lt $((R - 1)) ] && { rm -f $d/d${k}_*.bin; echo "  while learning: $(drive d$k $((2001 + k * 100)) 8 5 4 $m/planner_$k.bytes rec)" | tee -a $m/curve.txt; }
done
cp $m/planner_$((R - 1)).bytes $m/planner.bytes; cp $m/planner_$((R - 1)).bytes.json $m/planner.bytes.json
mkdir -p ../../unity/Assets/OctoDrive/Resources && cp $m/planner.bytes ../../unity/Assets/OctoDrive/Resources/planner.bytes   # where Play looks for it (key I)
(EMODEL=planner PNET=$m/planner.bytes EXAM=3 ./$b/h.exe 2>&1 > $d/exam_guarded.txt) &
(EMODEL=planner EALONE=1 PNET=$m/planner.bytes EXAM=3 ./$b/h.exe 2>&1 > $d/exam_alone.txt) &
wait
echo "exam, with the safety driver: $(tail -2 $d/exam_guarded.txt | tr '\n' ' ')" | tee -a $m/curve.txt
echo "exam, alone: $(tail -2 $d/exam_alone.txt | tr '\n' ' ')" | tee -a $m/curve.txt
