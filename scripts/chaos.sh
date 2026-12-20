#!/usr/bin/env bash
# Chaos demo: hard-kill the worker while it is processing, restart it, and prove
# every load is matched exactly once (at-least-once delivery + idempotent consumer).
set -euo pipefail
N=${N:-200}
API=${API:-http://localhost:8080}
sqlq() {
  docker compose exec -T sql /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa \
    -P 'Haulpath_Dev#1234' -d haulpath -h -1 -W -Q "SET NOCOUNT ON; $1" | tr -d '[:space:]'
}

before=$(sqlq "select count(*) from Matches")
echo "matches before: $before"

echo "posting $N loads..."
seq "$N" | xargs -P 16 -I{} curl -fsS -o /dev/null -X POST "$API/loads" \
  -H 'content-type: application/json' -d '{"region":"TX","equipment":"reefer","weightLbs":1000}'

echo "SIGKILL worker mid-processing"
docker compose kill -s SIGKILL worker >/dev/null
sleep 3
mid=$(sqlq "select count(*) from Matches")
echo "matched before crash: $((mid - before)) / $N"
echo "restarting worker (in-flight messages come back after the 30s lock expires)"
docker compose start worker >/dev/null

for _ in $(seq 1 90); do
  now=$(sqlq "select count(*) from Matches")
  [ $((now - before)) -ge "$N" ] && break
  sleep 2
done
sleep 5   # let any redelivered duplicates land, to prove they are absorbed
after=$(sqlq "select count(*) from Matches")
dupes=$(sqlq "select count(*) - count(distinct LoadId) from Matches")
delta=$((after - before))
echo "matched after recovery: $delta / $N, duplicate rows: $dupes"
if [ "$delta" -ne "$N" ] || [ "$dupes" -ne 0 ]; then
  echo "FAIL: expected exactly $N new matches and 0 duplicates"; exit 1
fi
echo "PASS: every load matched exactly once despite the crash"
