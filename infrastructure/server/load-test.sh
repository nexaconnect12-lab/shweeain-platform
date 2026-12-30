#!/bin/bash
# How many visitors at once this server can take (K-184; README.md, "Load test").
#   bash load-test.sh           the test, about 10 to 20 minutes; Ctrl+C stops it and cleans up
#   bash load-test.sh --clean   removes what an interrupted test left, and its images
#
# Everything runs in containers named toheain-loadtest-* on a closed network of their own, with a new, empty database
# and invented ads. It never reads .env and never touches the containers, volumes or data of the site. The test gives
# way to the site when both need the processor, and it stops by itself when the site gets slow.
set -euo pipefail
export LC_ALL=C MSYS_NO_PATHCONV=1
cd "$(dirname "$0")"

name=toheain-loadtest
web_copies="${LOADTEST_WEB_COPIES:-2}"             # like WEB_COPIES in docker-compose.yml
images="${LOADTEST_IMAGES:-shweeain-server}"        # <prefix>-search, -gateway and -web, as docker compose built them
live="${LOADTEST_LIVE_URL-https://toheain.com/en}"  # watched during the test; empty: not watched
listings="${LOADTEST_LISTINGS:-100000}"
steps="${LOADTEST_STEPS:-50 100 200 400 800}"       # visitors at once, each doing something every 10 seconds
seconds="${LOADTEST_SECONDS:-45}"                   # length of one step
cpus="${LOADTEST_CPUS:-}"                           # e.g. 0,1: use only these processors (trial on a bigger computer)
max_search_ms=300                                   # NFR-PERF-01
max_page_ms=1000
max_live_ms=5000
postgres_image='postgis/postgis:17-3.7@sha256:c4c424f996dad4a871e94ec161c8cebe9721e7654d5cef36a3d2b0b94be5d30a'
k6_image='grafana/k6@sha256:3d8e5c7f1d53ec59408c2ffbd9943602a0985ffcbd4a2430ec00f3ffca89796e'

leftovers() { docker ps -aq --filter "label=$name"; }

clean() {
    local ids
    ids="$(leftovers)"
    # shellcheck disable=SC2086 # one ID per word
    [ -z "$ids" ] || docker rm -f -v $ids > /dev/null
    docker volume rm "$name" > /dev/null 2>&1 || true
    docker network rm "$name" > /dev/null 2>&1 || true
}

fail() { echo "ERROR: $*" >&2; exit 1; }

if [ "${1:-}" = "--clean" ]; then
    clean
    docker image rm "$name-tool" "$k6_image" > /dev/null 2>&1 || true
    echo "Cleaned up. The site was not touched."
    exit 0
fi

[ $# -eq 0 ] || fail "Use: bash load-test.sh [--clean]"
[ -z "$(leftovers)" ] || fail "A test is running or was interrupted. If none is running: bash load-test.sh --clean"
for service in search gateway web; do
    docker image inspect "$images-$service" > /dev/null 2>&1 || fail "Image $images-$service is missing."
done

free_mb="$(awk '/^MemAvailable/ { print int($2 / 1024) }' /proc/meminfo 2> /dev/null || true)"
if [ -n "$free_mb" ] && [ "$free_mb" -lt 1500 ]; then
    fail "Only $free_mb MB of memory free; the test needs 1500 MB. Nothing was started."
fi

free_disk_mb="$(df -Pm . | awk 'NR == 2 { print $4 }')"
[ "$free_disk_mb" -ge 6000 ] || fail "Only $free_disk_mb MB of disk free; the test needs 6000 MB. Nothing was started."

# Milliseconds the real site needs for a page; 99999 when it does not answer.
live_ms() {
    local answer
    answer="$(env -u MSYS_NO_PATHCONV curl -fsS -o /dev/null --max-time 8 -w '%{time_total}' "$live" 2> /dev/null)" || { echo 99999; return; }
    awk -v s="$answer" 'BEGIN { printf "%d", s * 1000 }'
}

if [ -n "$live" ]; then
    now_ms="$(live_ms)"
    [ "$now_ms" -lt "$max_live_ms" ] || fail "$live does not answer quickly now, so this is not a good moment. Nothing was started."
    echo "The site answers in $now_ms ms before the test."
fi

trap clean EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP

secret() { od -An -tx1 -N24 /dev/urandom | tr -d ' \n'; }
POSTGRES_PASSWORD="$(secret)"; SHWEEAIN_MIGRATOR_PASSWORD="$(secret)"; SHWEEAIN_CORE_PASSWORD="$(secret)"
SHWEEAIN_SEARCH_PASSWORD="$(secret)"; SHWEEAIN_SEARCH_API_PASSWORD="$(secret)"; KEYCLOAK_DB_PASSWORD="$(secret)"
export POSTGRES_PASSWORD SHWEEAIN_MIGRATOR_PASSWORD SHWEEAIN_CORE_PASSWORD SHWEEAIN_SEARCH_PASSWORD SHWEEAIN_SEARCH_API_PASSWORD KEYCLOAK_DB_PASSWORD

# Less processor time than the site when both want it, and the first to go when memory runs out.
common=(--label "$name" --cpu-shares 256 --oom-score-adj 800 --security-opt no-new-privileges:true)
[ -z "$cpus" ] || common+=(--cpuset-cpus "$cpus")

echo "1/4 Preparing (the first time this downloads the test program k6, about 110 MB)"
docker image inspect "$k6_image" > /dev/null 2>&1 || docker pull -q "$k6_image" > /dev/null
docker build -q -f Dockerfile.loadtest -t "$name-tool" ../.. > /dev/null
docker network create --internal --label "$name" "$name" > /dev/null
docker volume create --label "$name" "$name" > /dev/null

docker create --name "$name-db" --network "$name" "${common[@]}" --memory 800m \
    -e POSTGRES_DB=shweeain -e POSTGRES_USER=loadtest_admin -e POSTGRES_PASSWORD -e SHWEEAIN_MIGRATOR_PASSWORD -e SHWEEAIN_CORE_PASSWORD \
    -e SHWEEAIN_SEARCH_PASSWORD -e SHWEEAIN_SEARCH_API_PASSWORD -e KEYCLOAK_DB_PASSWORD "$postgres_image" > /dev/null
docker cp -q ../database/init/. "$name-db:/docker-entrypoint-initdb.d/"
docker start "$name-db" > /dev/null

wait_for() {   # part, command…
    local part="$1" tries=0
    shift
    until "$@" > /dev/null 2>&1; do
        tries=$((tries + 1))
        if [ "$tries" -ge "${LOADTEST_TRIES:-60}" ]; then
            docker logs "$name-$part" 2>&1 | grep -v "^   at " | tail -n 12 | cut -c1-400 >&2 || true
            fail "The test copy of \"$part\" did not start; its last messages are above."
        fi

        sleep 2
    done
}

answers() {   # container, port, path
    docker exec "$name-$1" bash -c "exec 3<>/dev/tcp/127.0.0.1/$2 && printf 'GET $3 HTTP/1.0\r\nHost: localhost\r\n\r\n' >&3 && head -1 <&3 | grep -q ' 200'"
}

wait_for db docker exec "$name-db" pg_isready -h 127.0.0.1 -U loadtest_admin -d shweeain
docker exec "$name-db" psql -v ON_ERROR_STOP=1 -U loadtest_admin -d shweeain -qAt -c "ALTER DATABASE shweeain SET shweeain.bench = 'on'"

echo "2/4 Writing $listings invented ads into the test database"
Postgres__Password="$SHWEEAIN_MIGRATOR_PASSWORD" docker run --rm --name "$name-seed" --network "container:$name-db" "${common[@]}" --memory 500m \
    --user 0 -v "$name:/out" -e Postgres__Host=127.0.0.1 -e Postgres__Port=5432 -e Postgres__Database=shweeain -e Postgres__Username=shweeain_migrator \
    -e Postgres__Password -e Postgres__SessionRole=shweeain_owner -e Logging__LogLevel__Default=Critical \
    "$name-tool" seed --listings "$listings" --out /out 2> >(grep -v libgssapi >&2)   # a library the tool does not need

echo "3/4 Starting a second search, gateway and website for the test"
# Redis is only looked at by the health check, so the test has none. The visitor limits are off: all requests come from one address.
Postgres__Password="$SHWEEAIN_SEARCH_API_PASSWORD" Search__CursorSigningKey="$(secret)" docker run -d --name "$name-search" --network "$name" "${common[@]}" --memory 500m \
    -e Postgres__Host="$name-db" -e Postgres__Port=5432 -e Postgres__Database=shweeain -e Postgres__Username=shweeain_search_api -e Postgres__Password \
    -e Search__CursorSigningKey -e Auth__Authority=https://login.invalid/realms/shweeain -e Problems__TypeBaseUri=https://loadtest.invalid/problems/ \
    -e Redis__Host=127.0.0.1 -e Redis__Port=1 -e Redis__Password=unused \
    -e Search__SearchRequestsPerMinute=100000 -e Search__CountRequestsPerMinute=100000 "$images-search" > /dev/null
docker run -d --name "$name-gateway" --network "$name" "${common[@]}" --memory 300m \
    -e ReverseProxy__Clusters__search__Destinations__primary__Address="http://$name-search:8080/" "$images-gateway" > /dev/null
web_urls=''
for copy in $(seq "$web_copies"); do
    docker run -d --name "$name-web$copy" --network "$name" "${common[@]}" --memory 500m \
        -e SHWEEAIN_API_URL="http://$name-gateway:8080" -e SHWEEAIN_SITE_URL=https://loadtest.invalid -e SHWEEAIN_SITE_INDEXING=deny \
        -e SHWEEAIN_PAGES_PER_MINUTE=0 -e SHWEEAIN_BACKGROUND_PER_MINUTE=0 "$images-web" > /dev/null
    web_urls="$web_urls${web_urls:+,}http://$name-web$copy:3000"
done
wait_for search answers search 8080 /health/live
wait_for gateway answers gateway 8080 /health/live
for copy in $(seq "$web_copies"); do wait_for "web$copy" answers "web$copy" 3000 /en; done

result=''; live_worst=0; busiest=''; stopped=0; health=''

# All processor time so far, then the parts idle, waiting for the disk, and taken by other customers of the same machine.
processor() { awk '/^cpu / { for (i = 2; i <= 9; i++) all += $i; print all + 0, $5 + 0, $6 + 0, $9 + 0; exit }' /proc/stat 2> /dev/null || echo 0 0 0 0; }
swapped_in() { awk '/^pswpin/ { n = $2 } END { print n + 0 }' /proc/vmstat 2> /dev/null || echo 0; }
free_now() { awk '/^MemAvailable/ { n = int($2 / 1024) } END { print n + 0 }' /proc/meminfo 2> /dev/null || echo 0; }

step() {   # visitors, seconds
    local slow=0 polls=0 ms before after swap_before least_free now_free
    result=''; live_worst=0; busiest=''
    docker create --name "$name-k6" --network "$name" "${common[@]}" --memory 500m --user 0 -v "$name:/out" \
        -e BASE_URL="http://$name-gateway:8080" -e WEB_URL="$web_urls" -e DATA=/out/bench-data.json \
        -e VISITORS="$1" -e DURATION="$2s" "$k6_image" run --quiet /scripts/capacity.js > /dev/null
    docker cp -q ../../tests/performance/search/. "$name-k6:/scripts/"
    docker start "$name-k6" > /dev/null
    before="$(processor)"; swap_before="$(swapped_in)"; least_free="$(free_now)"
    while [ "$(docker inspect -f '{{.State.Running}}' "$name-k6")" = true ]; do
        polls=$((polls + 1))
        if [ -n "$live" ]; then
            ms="$(live_ms)"
            [ "$ms" -le "$live_worst" ] || live_worst="$ms"
            if [ "$ms" -ge "$max_live_ms" ]; then slow=$((slow + 1)); else slow=0; fi
            if [ "$slow" -ge 2 ]; then
                docker kill "$name-k6" > /dev/null 2>&1 || true
                stopped=1
                break
            fi
        fi

        now_free="$(free_now)"
        [ "$now_free" -ge "$least_free" ] || least_free="$now_free"
        if [ "$polls" -eq 5 ]; then
            # shellcheck disable=SC2046 # one ID per word
            busiest="$(docker stats --no-stream --format '{{.Name}} {{.CPUPerc}}' $(leftovers) | sed "s/^$name-//" | sort -k2 -rn | head -4 | tr '\n' ' ')"
        fi
        sleep 2
    done
    after="$(processor)"
    health="$(awk -v b="$before" -v a="$after" -v s="$(($(swapped_in) - swap_before))" -v m="$least_free" 'BEGIN {
        split(b, x); split(a, y); all = y[1] - x[1]; if (all <= 0) all = 1
        printf "busy %d%%, disk wait %d%%, taken by others %d%%, free %d MB, swapped in %d MB", 100 - 100 * (y[2] - x[2] + y[3] - x[3] + y[4] - x[4]) / all, 100 * (y[3] - x[3]) / all, 100 * (y[4] - x[4]) / all, m, s * 4 / 1024 }')"
    result="$(docker logs "$name-k6" 2>&1 | sed -n 's/^RESULT //p')"
    if [ -z "$result" ] && [ "$stopped" -eq 0 ]; then
        docker logs --tail 15 "$name-k6" >&2
        fail "The test program stopped early."
    fi
    docker rm -f "$name-k6" > /dev/null
}

echo "4/4 Measuring: ${steps// /, } visitors at once"
step 100 "${LOADTEST_WARMUP:-90}"   # warm-up, not counted: programs and database are slow at first
report="$HOME/load-test-$(date -u +%Y-%m-%d-%H%M).txt"
{
    echo "$(date -u +%Y-%m-%dT%H:%MZ), $listings invented ads, $(nproc) processors${cpus:+ (used: $cpus)}, version $(git log -1 --format=%h 2> /dev/null || echo unknown)"
    printf '%8s %12s %14s %12s %12s %8s %9s %10s  %s\n' visitors 'search 95%' 'search median' 'page 95%' 'page median' failed 'too late' 'real site' 'busiest parts (100% = 1 processor)'
} | tee "$report"

good=0; missed=0
for visitors in $steps; do
    [ "$stopped" -eq 1 ] || step "$visitors" "$seconds"
    if [ "$stopped" -eq 1 ]; then
        echo "Stopped: the real site became slow (${live_worst} ms) with $visitors test visitors." | tee -a "$report"
        break
    fi

    read -r search_ms search_median page_ms page_median failed late _ <<< "$result"
    printf '%8s %9s ms %11s ms %9s ms %9s ms %7s%% %8s%% %10s  %s\n' "$visitors" "$search_ms" "$search_median" "$page_ms" "$page_median" "$failed" "$late" "${live:+$live_worst ms}" "$busiest" | tee -a "$report"
    echo "         server: $health" | tee -a "$report"
    if ! awk -v s="$search_ms" -v p="$page_ms" -v f="$failed" -v l="$late" -v ms="$max_search_ms" -v mp="$max_page_ms" 'BEGIN { exit !(s <= ms && p <= mp && f < 1 && l < 1) }'; then
        echo "         too slow: search over $max_search_ms ms, page over $max_page_ms ms, or 1% failed or too late" | tee -a "$report"
        missed=$((missed + 1))
        [ "$missed" -lt 2 ] || break   # one more step after the first slow one, to see whether it was chance
        continue
    fi

    good="$visitors"; missed=0
done

if [ "$good" -eq 0 ]; then echo "Result: no step was passed. Saved in $report"; else echo "Result: quick for up to $good visitors at once. Saved in $report"; fi | tee -a "$report"
