#!/bin/bash
# ./plan_record.sh <build> <tag> <first seed> <runs> <seeds a run> <minutes>   the autopilot drives, recorded
# (PLAN=record), `runs` at once; the rows go to data/planner/<tag>_<n>.bin
gate() { while [ $(jobs -rp | wc -l) -ge $(cat .pjobs 2>/dev/null || echo ${PJOBS:-8}) ]; do sleep 2; done; }   # how many drives at once: PJOBS, or the number in the file .pjobs (read each time: change it while a run is going)
b=$1; tag=$2; first=$3; runs=$4; per=$5; min=$6; d=../../data/planner; mkdir -p $d; rm -f $d/${tag}_*.bin $d/${tag}_*.log
for i in $(seq 0 $((runs - 1))); do
  seeds=$(seq -s, $((first + i * per)) $((first + i * per + per - 1)))
  gate; PLAN=record POUT=$d/${tag}_$i.bin ./$b/h.exe $min $seeds > $d/${tag}_$i.log 2>&1 &
done
wait; cat $d/${tag}_*.log | grep -c "PLAN record"
