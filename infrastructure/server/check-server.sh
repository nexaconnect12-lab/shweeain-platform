#!/bin/bash
# Checks the test server and writes an e-mail when something is wrong (README.md, "Alerts").
#   bash check-server.sh             one check; cron runs it every 5 minutes
#   bash check-server.sh --show      one check on the screen; sends nothing and remembers nothing
#   bash check-server.sh --install   sends a test e-mail, then adds the cron job; may be repeated
#
# An e-mail goes out when a problem is there in 2 checks in a row, once a day while it lasts, and when it is gone for
# 3 checks. A short e-mail every Monday proves that the check itself still works. It uses the SMTP settings of .env and
# writes to ALERT_EMAIL, or to SUPPORT_EMAIL without it. It cannot report that the whole server is down: that needs a
# check from outside.
set -uo pipefail
umask 077
export LC_ALL=C
cd "$(dirname "$0")" || exit 1
here="$PWD"

env_file="${ALERT_ENV_FILE:-.env}"
state_dir="${ALERT_STATE_DIR:-$HOME/.local/state/toheain-alerts}"
backups="${ALERT_BACKUP_DIR:-$HOME/backups}"
max_backup_hours="${ALERT_MAX_BACKUP_HOURS:-26}"
max_disk_percent="${ALERT_MAX_DISK_PERCENT:-85}"
min_memory_mb="${ALERT_MIN_MEMORY_MB:-400}"
min_certificate_days="${ALERT_MIN_CERTIFICATE_DAYS:-14}"
max_waiting_minutes="${ALERT_MAX_WAITING_MINUTES:-30}"
max_lookup_percent="${ALERT_MAX_LOOKUP_PERCENT:-80}"
now="${ALERT_NOW:-$(date +%s)}"

# One value of .env, without the quotes around it. Never printed.
setting() {
    local value
    value="$(sed -n "s/^$1=//p" "$env_file" 2> /dev/null | tail -n 1 | tr -d '\r')"
    case "$value" in
        \'*\') value="${value#\'}"; value="${value%\'}" ;;
        \"*\") value="${value#\"}"; value="${value%\"}" ;;
    esac
    printf '%s' "$value"
}

send_mail() {   # subject, text on standard input
    local to from host port user password message
    to="$(setting ALERT_EMAIL)"; [ -n "$to" ] || to="$(setting SUPPORT_EMAIL)"
    from="$(setting SMTP_FROM)"; host="$(setting SMTP_HOST)"; port="$(setting SMTP_PORT)"
    user="$(setting SMTP_USER)"; password="$(setting SMTP_PASSWORD)"
    [ -n "$to" ] && [ -n "$from" ] && [ -n "$host" ] || { echo "The e-mail settings in .env are not complete." >&2; return 1; }
    message="$(mktemp)" || return 1
    {
        printf 'From: TohEain server <%s>\r\nTo: <%s>\r\nSubject: %s\r\nDate: %s\r\n' "$from" "$to" "$1" "$(date -R)"
        printf 'MIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n'
        sed 's/$/\r/'
    } > "$message"
    # The password goes through standard input: arguments can be read by every program on the server.
    user="${user//\\/\\\\}"; password="${password//\\/\\\\}"
    printf 'user = "%s:%s"\n' "${user//\"/\\\"}" "${password//\"/\\\"}" |
        curl --config - --silent --show-error --max-time 60 --ssl-reqd --url "smtp://$host:${port:-587}" \
            --mail-from "$from" --mail-rcpt "$to" --upload-file "$message"
    local result=$?
    rm -f -- "$message"
    return $result
}

declare -A problems=()   # key -> text
unknown=' '              # keys that could not be checked: neither a problem nor solved
problem() { problems[$1]="$2"; }
cannot_check() { unknown+="$1 "; }

check_services() {
    local expected listing service copies state health ids count started
    if ! expected="$(docker compose config --services 2> /dev/null)" || [ -z "$expected" ] ||
        ! listing="$(docker compose ps -a --format '{{.Service}} {{.State}} {{.Health}}' 2> /dev/null)"; then
        problem docker "Docker does not answer, or a setting is missing in .env. Look: docker compose ps"
        for service in caddy gateway core search indexer web admin postgres redis rabbitmq keycloak storage; do
            cannot_check "service-$service"
        done
        return
    fi
    for service in $expected; do
        [ "$service" != migrate ] || continue   # runs once and ends
        copies="$(sed -n "s/^$service //p" <<< "$listing")"   # one line for each copy
        while read -r state health; do
            if [ "$state" != running ]; then
                problem "service-$service" "Service $service is not running (${state:-missing}). Look: docker compose logs --tail 50 $service"
            elif [ -n "$health" ] && [ "$health" != healthy ]; then
                problem "service-$service" "Service $service runs but is not well ($health). Look: docker compose logs --tail 50 $service"
            fi
        done <<< "$copies"
    done
    # A service that crashes and starts again looks fine in between.
    ids="$(docker compose ps -q 2> /dev/null)"
    [ -n "$ids" ] || return
    while read -r service count started; do
        [ "${count:-0}" -gt 0 ] 2> /dev/null || continue
        started="$(date -d "$started" +%s 2> /dev/null)" || continue
        [ $((now - started)) -ge 900 ] || [ -n "${problems[service-$service]:-}" ] ||
            problem "service-$service" "Service $service crashed and was started again. Look: docker compose logs --tail 100 $service"
    done < <(docker inspect --format '{{index .Config.Labels "com.docker.compose.service"}} {{.RestartCount}} {{.State.StartedAt}}' $ids 2> /dev/null)
}

check_addresses() {
    local domain name url code
    domain="$(setting DOMAIN)"
    [ -n "$domain" ] || { problem domain "DOMAIN is missing in .env."; return; }
    while read -r name url; do
        code="$(curl --silent --output /dev/null --max-time 20 --write-out '%{http_code}' "$url")"
        case "$code" in
            2?? | 3??) ;;
            000) problem "address-$name" "The $name does not answer: $url" ;;
            *) problem "address-$name" "The $name answers with error $code: $url" ;;
        esac
    done << LIST
app-server https://api.$domain/health/ready
website https://$domain/en
sign-in-page https://login.$domain/realms/shweeain/.well-known/openid-configuration
staff-portal https://staff.$domain/
LIST
    for name in "$domain" "api.$domain" "login.$domain" "staff.$domain"; do
        local certificate
        certificate="$(timeout 20 openssl s_client -connect "$name:443" -servername "$name" < /dev/null 2> /dev/null)"
        case "$certificate" in
            *'BEGIN CERTIFICATE'*)
                openssl x509 -noout -checkend $((min_certificate_days * 86400)) <<< "$certificate" > /dev/null 2>&1 ||
                    problem "certificate-$name" "The certificate of $name ends in less than $min_certificate_days days and was not renewed. Look: docker compose logs caddy" ;;
            *) cannot_check "certificate-$name" ;;   # the address itself is reported above
        esac
    done
}

check_machine() {
    local used memory newest='' set oldest
    used="$(df -P / | awk 'NR == 2 { sub("%", "", $(NF - 1)); print $(NF - 1) }')"
    [ "${used:-0}" -lt "$max_disk_percent" ] ||
        problem disk "The disk is $used% full. Old images are the usual reason: docker image prune"
    used="$(df -Pi / | awk 'NR == 2 { sub("%", "", $(NF - 1)); print $(NF - 1) }')"
    case "$used" in '' | *[!0-9]*) ;; *) [ "$used" -lt "$max_disk_percent" ] || problem files "The disk has nearly no room for more files ($used% used)." ;; esac
    memory="$(awk '/^(MemAvailable|SwapFree):/ { kb += $2 } END { print int(kb / 1024) }' "${ALERT_MEMINFO:-/proc/meminfo}")"
    [ "$memory" -ge "$min_memory_mb" ] || problem memory "Only $memory MB of memory are free. Look: docker stats --no-stream"
    for set in "$backups"/shweeain-[0-9]*Z; do [ -d "$set" ] && newest="$(basename "$set")"; done
    oldest="shweeain-$(date -u -d "@$((now - max_backup_hours * 3600))" +%Y%m%dT%H%M%SZ)"
    if [ -z "$newest" ]; then
        problem backup "There is no backup in $backups."
    elif [[ $newest < $oldest ]]; then
        problem backup "The newest backup ($newest) is older than $max_backup_hours hours. Look: tail -n 30 ~/backup.log"
    fi
    newest_backup="${newest:-none}"
}

# Work between the services: something stuck here means new ads or notices do not arrive.
check_queues() {
    local list failed waiting
    if list="$(docker compose exec -T rabbitmq rabbitmqctl -q list_queues -p shweeain name messages < /dev/null 2> /dev/null)" && [ -n "$list" ]; then
        failed="$(awk '$1 ~ /\.dlq$/ && $2 > 0 { printf "%s%s (%s)", sep, $1, $2; sep = ", " }' <<< "$list")"
        [ -z "$failed" ] || problem failed-messages "Messages between the services failed for good: $failed. New ads or notices can be missing."
    else
        cannot_check failed-messages
    fi
    # shellcheck disable=SC2016 # expanded in the container
    waiting="$(docker compose exec -T postgres bash -c 'exec psql -X -At -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d shweeain -c "$0"' "
        SELECT count(*) FROM (
            SELECT occurred_at FROM listing.outbox WHERE published_at IS NULL
            UNION ALL SELECT occurred_at FROM wanted.outbox WHERE published_at IS NULL
            UNION ALL SELECT occurred_at FROM profile.outbox WHERE published_at IS NULL
            UNION ALL SELECT occurred_at FROM messaging.outbox WHERE published_at IS NULL
            UNION ALL SELECT occurred_at FROM alert.outbox WHERE published_at IS NULL
            UNION ALL SELECT occurred_at FROM location.outbox WHERE published_at IS NULL
        ) o WHERE occurred_at < now() - interval '$max_waiting_minutes minutes'" < /dev/null 2> /dev/null)"
    case "$waiting" in
        '' | *[!0-9]*) cannot_check waiting-messages ;;
        0) ;;
        *) problem waiting-messages "$waiting changes wait longer than $max_waiting_minutes minutes to reach the search. Look: docker compose logs --tail 50 core" ;;
    esac
}

# Many new addresses in a day: members post more than expected, or somebody copies the address data (K-25).
check_address_lookups() {
    local used
    # shellcheck disable=SC2016 # expanded in the container
    used="$(docker compose exec -T postgres bash -c 'exec psql -X -At -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d shweeain -c "$0"' "
        SELECT COALESCE((
            SELECT d.asked || ' of ' || d.day_limit FROM location.address_lookup_day d JOIN location.country c ON c.code = d.country_code
            WHERE d.day = (now() AT TIME ZONE c.time_zone_id)::date AND d.asked * 100.0 >= d.day_limit * $max_lookup_percent
            ORDER BY d.asked DESC LIMIT 1), 'fine')" < /dev/null 2> /dev/null)"
    case "$used" in
        fine) ;;
        [0-9]*' of '[0-9]*) problem address-lookups "$used new addresses a day were already looked up. At the limit, ads at new addresses cannot be posted until midnight. Is somebody copying addresses? Limit: ADDRESS_LOOKUPS_PER_DAY in .env" ;;
        *) cannot_check address-lookups ;;
    esac
}

run_checks() {
    newest_backup=none
    check_services
    check_addresses
    check_machine
    check_queues
    check_address_lookups
}

footer() {
    printf '\nServer: %s, %s UTC\nSign in, then: cd %s && docker compose ps\n' "$(setting DOMAIN)" "$(date -u -d "@$now" '+%Y-%m-%d %H:%M')" "$here"
}

show() {
    local key
    run_checks
    for key in "${!problems[@]}"; do echo "PROBLEM: ${problems[$key]}"; done | sort
    [ "$unknown" = ' ' ] || echo "Could not check:$unknown"
    [ ${#problems[@]} -eq 0 ] || return 1
    [ "$unknown" = ' ' ] || return 1
    echo "All fine. Newest backup: $newest_backup"
}

check_and_report() {
    mkdir -p "$state_dir" || exit 1
    exec 9> "$state_dir/lock"
    if command -v flock > /dev/null; then flock -n 9 || exit 0; fi   # the last check is still running
    local state="$state_dir/state" last_mail=0 week='' key bad good mailed text body='' subject='' failed=0
    declare -A bads=() goods=() maileds=() texts=()
    if [ -f "$state" ]; then
        while IFS=$'\t' read -r key bad good mailed text; do
            case "$key" in
                '') ;;
                last-mail) last_mail="$bad" ;;
                week) week="$bad" ;;
                *) bads[$key]="$bad"; goods[$key]="$good"; maileds[$key]="$mailed"; texts[$key]="$text" ;;
            esac
        done < "$state"
    fi
    run_checks

    local new=() lasting=() solved=()
    for key in "${!problems[@]}"; do
        bads[$key]=$((${bads[$key]:-0} + 1)); goods[$key]=0; maileds[$key]="${maileds[$key]:-0}"; texts[$key]="${problems[$key]}"
        if [ "${maileds[$key]}" = 1 ]; then lasting+=("$key"); elif [ "${bads[$key]}" -ge 2 ]; then new+=("$key"); fi
    done
    for key in "${!bads[@]}"; do
        [ -z "${problems[$key]:-}" ] || continue
        case "$unknown" in *" $key "*) [ "${maileds[$key]}" != 1 ] || lasting+=("$key"); continue ;; esac
        goods[$key]=$((goods[$key] + 1))
        if [ "${maileds[$key]}" != 1 ]; then unset "bads[$key]"
        elif [ "${goods[$key]}" -ge 3 ]; then solved+=("$key")
        fi
    done

    if [ ${#new[@]} -gt 0 ]; then subject="[TohEain] Problem on the server"
    elif [ ${#lasting[@]} -gt 0 ] && [ $((now - last_mail)) -ge 86400 ]; then subject="[TohEain] Still a problem on the server"
    elif [ ${#solved[@]} -gt 0 ]; then
        subject="[TohEain] Solved"
        [ ${#lasting[@]} -eq 0 ] || subject="[TohEain] Partly solved"
    fi
    if [ -n "$subject" ]; then
        [ ${#new[@]} -eq 0 ] || body+="NEW:"$'\n'"$(for key in "${new[@]}"; do echo "- ${texts[$key]}"; done | sort)"$'\n\n'
        [ ${#lasting[@]} -eq 0 ] || body+="STILL THERE:"$'\n'"$(for key in "${lasting[@]}"; do echo "- ${texts[$key]}"; done | sort)"$'\n\n'
        [ ${#solved[@]} -eq 0 ] || body+="SOLVED:"$'\n'"$(for key in "${solved[@]}"; do echo "- ${texts[$key]}"; done | sort)"$'\n\n'
        echo "$(date -u -d "@$now" '+%Y-%m-%d %H:%M') $subject"$'\n'"$body"
        if { printf '%s' "$body"; footer; } | send_mail "$subject"; then
            last_mail="$now"
            for key in "${new[@]}"; do maileds[$key]=1; done
            for key in "${solved[@]}"; do unset "bads[$key]"; done
        else
            echo "The e-mail could not be sent; the next check tries again." >&2
            failed=1
        fi
    elif [ ${#bads[@]} -eq 0 ] && [ "$(date -u -d "@$now" +%u)" = 1 ] && [ "$(date -u -d "@$now" +%-H)" -ge 1 ] &&
        [ "$week" != "$(date -u -d "@$now" +%G-%V)" ]; then
        if { printf 'Everything works. This e-mail comes every Monday; when it stays away, look at the server.\n\nNewest backup: %s\nDisk used: %s\n' \
            "$newest_backup" "$(df -P / | awk 'NR == 2 { print $(NF - 1) }')"; footer; } | send_mail "[TohEain] All fine this week"; then
            week="$(date -u -d "@$now" +%G-%V)"
        else
            failed=1
        fi
    fi

    {
        printf 'last-mail\t%s\nweek\t%s\n' "$last_mail" "$week"
        for key in "${!bads[@]}"; do printf '%s\t%s\t%s\t%s\t%s\n' "$key" "${bads[$key]}" "${goods[$key]}" "${maileds[$key]}" "${texts[$key]}"; done
    } > "$state.new" && mv "$state.new" "$state" || failed=1
    return $failed
}

install_job() {
    local job others
    command -v crontab > /dev/null || { echo "cron is not installed." >&2; exit 1; }
    { printf 'This is a test. The server writes to this address when something is wrong.\n'; footer; } |
        send_mail "[TohEain] Test of the alerts" || { echo "The test e-mail could not be sent. Nothing was changed." >&2; exit 1; }
    echo "Test e-mail sent. Look in the inbox and in the spam folder."
    job="*/5 * * * * bash $here/check-server.sh >> $HOME/alerts.log 2>&1"
    others="$(crontab -l 2> /dev/null | grep -vF '/check-server.sh ' || true)"
    printf '%s\n%s\n' "$others" "$job" | sed '/^$/d' | crontab - || exit 1
    echo "The server checks itself every 5 minutes. State now:"
    show || true
}

case "${1:-}" in
    '') check_and_report ;;
    --show) show ;;
    --install) install_job ;;
    *) echo "Usage: bash check-server.sh [--show | --install]" >&2; exit 2 ;;
esac
