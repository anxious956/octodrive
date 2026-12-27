#!/bin/bash
# ./plan_first.sh <build> <weights | echo | auto> [tag=first] [minutes=30] [first seed=9301]   a driver alone, no
# safety driver, on 48 drives kept for this: each ends at its first serious fault (a crash, a red light, a person or
# an animal touched, pulling out in front of a car, a DUR sign run, 20 s standing with the way clear, and the exam's
# other grave faults) or after the minutes given. Prints the kilometres per serious fault and what the faults were.
# `echo`: the autopilot's answers five times a second in the model's place; `auto`: the autopilot itself, every step.
# A set of drives is for one look: 9301-9348 (now for choosing between rounds) and 9401-9448 are used; the next is 9601.
gate() { while [ $(jobs -rp | wc -l) -ge $(cat .pjobs 2>/dev/null || echo ${PJOBS:-8}) ]; do sleep 2; done; }   # how many drives at once: PJOBS, or the number in the file .pjobs (read each time: change it while a run is going)
b=$1; w=$2; tag=${3:-first}; min=${4:-30}; start=${5:-9301}; d=../../data/planner; mkdir -p $d; rm -f $d/${tag}_*.log
for i in $(seq 0 7); do
  seeds=$(seq -s, $((start + i * 6)) $((start + i * 6 + 5))); gate
  if [ "$w" = echo ]; then PLAN=echo PALONE=1 PFIRST=1 ./$b/h.exe $min $seeds > $d/${tag}_$i.log 2>&1 &
  elif [ "$w" = auto ]; then PLAN=record PFIRST=1 ./$b/h.exe $min $seeds > $d/${tag}_$i.log 2>&1 &
  else PLAN=drive PALONE=1 PFIRST=1 PNET=$w ./$b/h.exe $min $seeds > $d/${tag}_$i.log 2>&1 & fi
done
wait
cat $d/${tag}_*.log | awk '/^FIRST/ {n++; m += $3; if ($NF != "none") f++} END {printf "%d drives, %.1f km, %d ended at a serious fault: %s km a serious fault\n", n, m / 1000, f, (f > 0 ? sprintf("%.1f", m / 1000 / f) : "no fault in")}'
cat $d/${tag}_*.log | grep "^FIRST" | grep -v " none$" | cut -d' ' -f5- | sed 's/crashed into.*/crashed/' | sort | uniq -c | sort -rn
