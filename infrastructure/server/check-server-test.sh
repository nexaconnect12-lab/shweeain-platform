#!/bin/bash
# Tests check-server.sh with stand-ins for docker, curl, openssl, df and crontab. Needs no server and sends no e-mail.
set -uo pipefail
script="$(cd "$(dirname "$0")" && pwd)/check-server.sh"
work="$(mktemp -d)"
trap 'rm -rf -- "${work:?}"' EXIT
mkdir "$work/bin" "$work/mails" "$work/home"
export FAKE="$work"

cat > "$work/bin/docker" <<'SH'
#!/bin/bash
[ ! -e "$FAKE/docker-down" ] || exit 1
case "$*" in
    'compose config --services') printf '%s\n' caddy core migrate postgres rabbitmq ;;
    'compose ps -a '*) cat "$FAKE/ps" ;;
    'compose ps -q') echo id ;;
    'inspect '*) cat "$FAKE/restarts" ;;
    *list_queues*) [ ! -e "$FAKE/rabbit-down" ] || exit 1; cat "$FAKE/queues" ;;
    *psql*address_lookup_day*) cat "$FAKE/lookups" ;;
    *psql*) cat "$FAKE/waiting" ;;
    *) echo "unexpected: docker $*" >> "$FAKE/unexpected"; exit 1 ;;
esac
SH
cat > "$work/bin/curl" <<'SH'
#!/bin/bash
case "$*" in
    *--upload-file*)
        [ ! -e "$FAKE/mail-down" ] || exit 7
        n=$(($(ls "$FAKE/mails" | wc -l) + 1))
        { echo "ARGS $*"; echo "CONFIG $(cat)"; cat "${!#}"; } > "$FAKE/mails/$n" ;;
    *) url="${!#}"; grep -qF "$url" "$FAKE/broken" && printf 502 || printf 200 ;;
esac
SH
cat > "$work/bin/openssl" <<'SH'
#!/bin/bash
case "$1" in s_client) echo '-----BEGIN CERTIFICATE-----' ;; x509) [ ! -e "$FAKE/certificate-old" ] ;; esac
SH
cat > "$work/bin/df" <<'SH'
#!/bin/bash
printf 'Filesystem Blocks Used Available Capacity Mounted\n/dev/x 100 1 99 %s%% /\n' "$(cat "$FAKE/disk")"
SH
cat > "$work/bin/crontab" <<'SH'
#!/bin/bash
if [ "$1" = -l ]; then cat "$FAKE/cron" 2> /dev/null; else cat > "$FAKE/cron.new"; mv "$FAKE/cron.new" "$FAKE/cron"; fi
SH
chmod +x "$work"/bin/*
export PATH="$work/bin:$PATH" HOME="$work/home"
export ALERT_ENV_FILE="$work/settings" ALERT_STATE_DIR="$work/state" ALERT_BACKUP_DIR="$work/backups" ALERT_MEMINFO="$work/meminfo"

cat > "$work/settings" <<'SH'
DOMAIN=example.test
SUPPORT_EMAIL=support@example.test
SMTP_HOST=smtp.example.test
SMTP_PORT=2587
SMTP_FROM=no-reply@example.test
SMTP_USER=mailer
SMTP_PASSWORD='pa"ss\word'
SH

start=1798329600   # Sunday 2026-12-27, 00:00 UTC
good() {
    rm -rf -- "${work:?}/state" "${work:?}/backups" "${work:?}"/mails/* "${work:?}"/*-down "${work:?}/certificate-old"
    printf '%s\n' 'caddy running ' 'core running healthy' 'postgres running healthy' 'rabbitmq running healthy' > "$work/ps"
    echo "core 0 2026-12-01T00:00:00.123456789Z" > "$work/restarts"
    printf 'search.indexer\t3\nsearch.indexer.dlq\t0\n' > "$work/queues"
    echo 0 > "$work/waiting"; echo fine > "$work/lookups"; echo 40 > "$work/disk"; : > "$work/broken"
    printf 'MemTotal: 4000000 kB\nMemAvailable: 1500000 kB\nSwapFree: 4000000 kB\n' > "$work/meminfo"
    mkdir -p "$work/backups/shweeain-20261226T190000Z"
    minute=0
}
check() { ALERT_NOW=$((start + minute * 60)) bash "$script" >> "$work/log" 2>&1; result=$?; minute=$((minute + 5)); }
mails() { ls "$work/mails" | wc -l | tr -d ' '; }
failures=0 count=0
expect() {   # description, wanted, actual
    count=$((count + 1))
    [ "$2" = "$3" ] || { echo "FAILED: $1: expected '$2', got '$3'"; failures=$((failures + 1)); }
}
has() { grep -qF -- "$2" "$work/mails/$1" 2> /dev/null && echo yes || echo no; }

good; check; check; check
expect 'all fine: no e-mail' 0 "$(mails)"

good; echo 'https://example.test/en' > "$work/broken"
check; expect 'one bad check: no e-mail yet' 0 "$(mails)"
check; expect 'two bad checks: e-mail' 1 "$(mails)"
expect 'subject' yes "$(has 1 'Subject: [TohEain] Problem on the server')"
expect 'says what is wrong' yes "$(has 1 'The website answers with error 502')"
expect 'to the support address' yes "$(has 1 'To: <support@example.test>')"
expect 'encrypted connection demanded' yes "$(has 1 '--ssl-reqd')"
expect 'password escaped' yes "$(has 1 'user = "mailer:pa\"ss\\word"')"
expect 'password not in the arguments' no "$(grep ARGS "$work/mails/1" | grep -q 'word' && echo yes || echo no)"
check; check; expect 'no repeat' 1 "$(mails)"
echo 90 > "$work/disk"; check; check
expect 'second problem: e-mail' 2 "$(mails)"
expect 'names the new one' yes "$(has 2 'The disk is 90% full')"
expect 'and the old one' yes "$(has 2 'STILL THERE:')"
minute=$((minute + 1435)); mkdir -p "$work/backups/shweeain-20261227T190000Z"; check
expect 'reminder after a day' yes "$(has 3 'Subject: [TohEain] Still a problem')"
: > "$work/broken"; check; check; expect 'not solved at once' 3 "$(mails)"
check; expect 'partly solved' yes "$(has 4 'Subject: [TohEain] Partly solved')"
echo 40 > "$work/disk"; check; check; check
expect 'solved' yes "$(has 5 'Subject: [TohEain] Solved')"

good; echo 'https://example.test/en' > "$work/broken"; check; : > "$work/broken"; check
echo 'https://example.test/en' > "$work/broken"; check
expect 'short hiccups: no e-mail' 0 "$(mails)"

good; touch "$work/mail-down"; echo 95 > "$work/disk"; check; check
expect 'mail server down: check fails' 1 "$result"
rm "$work/mail-down"; check; expect 'sent as soon as it works' 1 "$(mails)"

for case in 'core exited |Service core is not running (exited)' 'core running unhealthy|Service core runs but is not well (unhealthy)' $'core running healthy\ncore exited |Service core is not running (exited)' $'core running unhealthy\ncore running healthy|Service core runs but is not well (unhealthy)' '|Service core is not running (missing)'; do
    good; grep -v '^core' "$work/ps" > "$work/ps.new"; echo "${case%%|*}" >> "$work/ps.new"; mv "$work/ps.new" "$work/ps"; check; check
    expect "service: $case" yes "$(has 1 "${case#*|}")"
done
good; echo 'core 4 2026-12-26T23:58:00.5Z' > "$work/restarts"; check; check
expect 'crash loop' yes "$(has 1 'Service core crashed and was started again')"
good; printf 'search.indexer.dlq\t2\nadmin.reports.dlq\t0\n' > "$work/queues"; check; check
expect 'failed messages' yes "$(has 1 'failed for good: search.indexer.dlq (2).')"
good; echo 7 > "$work/waiting"; check; check
expect 'waiting changes' yes "$(has 1 '7 changes wait longer than 30 minutes')"
good; echo '400 of 500' > "$work/lookups"; check; check
expect 'many address lookups' yes "$(has 1 '400 of 500 new addresses a day were already looked up')"
echo fine > "$work/lookups"; check; check; check
expect 'solved after midnight' yes "$(has 2 'Subject: [TohEain] Solved')"
good; : > "$work/lookups"; check; check; expect 'lookups unreadable: no e-mail' 0 "$(mails)"
good; touch "$work/certificate-old"; check; check
expect 'certificate' yes "$(has 1 'The certificate of api.example.test ends in less than 14 days')"
good; printf 'MemAvailable: 100000 kB\nSwapFree: 0 kB\n' > "$work/meminfo"; check; check
expect 'memory' yes "$(has 1 'Only 97 MB of memory are free')"
good; rm -r "$work/backups/shweeain-20261226T190000Z"; check; check
expect 'no backup' yes "$(has 1 'There is no backup')"
good; minute=1320; check; expect 'backup 27 hours old, first check' 0 "$(mails)"; check
expect 'old backup' yes "$(has 1 'is older than 26 hours')"

good; grep -v '^core' "$work/ps" > "$work/ps.new"; mv "$work/ps.new" "$work/ps"; check; check
touch "$work/docker-down"; check; check; check; check
expect 'docker down: reported' yes "$(has 2 'Docker does not answer')"
expect 'docker down: core not called solved' no "$(cat "$work"/mails/* | grep -q SOLVED && echo yes || echo no)"
good; printf 'search.indexer.dlq\t2\n' > "$work/queues"; check; check; touch "$work/rabbit-down"; check; check; check; check
expect 'queues unreadable: not called solved' 1 "$(mails)"

good; minute=$((24 * 60 + 30)); mkdir -p "$work/backups/shweeain-20261227T190000Z"; check
expect 'Monday 00:30 UTC: too early' 0 "$(mails)"
minute=$((25 * 60)); check; check
expect 'one e-mail on Monday' 1 "$(mails)"
expect 'weekly text' yes "$(has 1 'Subject: [TohEain] All fine this week')"

good; echo '0 19 * * * other job' > "$work/cron"
bash "$script" --install > "$work/install" 2>&1; bash "$script" --install >> "$work/install" 2>&1
expect 'install: one job, others kept' 2 "$(wc -l < "$work/cron" | tr -d ' ')"
expect 'install: test e-mail' yes "$(has 1 'Subject: [TohEain] Test of the alerts')"
good; rm "$work/cron"; touch "$work/mail-down"; bash "$script" --install > /dev/null 2>&1
expect 'install without e-mail: refused' no "$([ -e "$work/cron" ] && echo yes || echo no)"
good; echo 'ALERT_EMAIL="me@example.test"' >> "$work/settings"; echo 95 > "$work/disk"; check; check
expect 'own address for alerts' yes "$(has 1 'To: <me@example.test>')"
expect 'password not in the log' no "$(grep -q 'word' "$work/log" "$work/install" && echo yes || echo no)"
expect 'no unexpected docker call' no "$([ -e "$work/unexpected" ] && echo yes || echo no)"

[ "$failures" = 0 ] || { echo "$failures of $count checks failed."; exit 1; }
echo "All $count checks passed."
