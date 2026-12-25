#!/bin/sh
# Per-service RabbitMQ users with the narrowest permissions their code needs (KNOWN_ISSUES K-18, THREAT_MODEL T-11).
# Runs inside the broker container on every start (docker-compose.yml) and in BrokerPermissionsTests; idempotent:
# existing users get the current password and permissions again. The default user stays the broker administrator,
# for the management UI only; no service connects with it.
#
#   shweeain_core            Core.Api: publishes the listing, location, profile, wanted and messaging events;
#                            consumes its notification.dispatch* and admin.reports* queues (bound to listing,
#                            messaging and alert events).
#   shweeain_search_indexer  Search.Indexer: publishes alert events; consumes its search.indexer* queues (bound to
#                            listing, location, profile and wanted events).
#
# Retries and dead-letter replays go through each service's own <queue>.requeue direct exchange, never the default
# exchange: write on amq.default would let a service publish into any queue, including the other service's.
# The queue prefixes follow the services' defaults (Notifications:Queue, AdminEvents:Queue, SearchIndexer:Queue);
# change SHWEEAIN_*_QUEUES when a deployment renames them.
set -eu

: "${RABBITMQ_CORE_PASSWORD:?RABBITMQ_CORE_PASSWORD is not set}"
: "${RABBITMQ_SEARCH_INDEXER_PASSWORD:?RABBITMQ_SEARCH_INDEXER_PASSWORD is not set}"
vhost="${RABBITMQ_DEFAULT_VHOST:-shweeain}"
core_queues="${SHWEEAIN_CORE_QUEUES:-notification\.dispatch|admin\.reports}"
indexer_queues="${SHWEEAIN_INDEXER_QUEUES:-search\.indexer}"
ready="${SHWEEAIN_USERS_READY_FILE:-/tmp/shweeain-users-ready}"

rm -f "$ready"
# This script runs as root: a command-line tool started before the broker would write the cookie file as root, and the
# broker could then not read it (K-177).
until [ -s "${RABBITMQ_COOKIE_FILE:-/var/lib/rabbitmq/.erlang.cookie}" ]; do sleep 1; done
until rabbitmq-diagnostics -q check_running >/dev/null 2>&1; do sleep 2; done
until rabbitmqctl -q list_vhosts | grep -qx "$vhost"; do sleep 1; done

ensure_user() {
    if rabbitmqctl -q list_users | awk '{print $1}' | grep -qx "$1"; then
        rabbitmqctl -q change_password "$1" "$2" >/dev/null
    else
        rabbitmqctl -q add_user "$1" "$2" >/dev/null
    fi
    rabbitmqctl -q set_user_tags "$1" >/dev/null   # no tags: no management UI or HTTP API
}

ensure_user shweeain_core "$RABBITMQ_CORE_PASSWORD"
rabbitmqctl -q set_permissions -p "$vhost" shweeain_core \
    "^((listing|location|profile|wanted|messaging|alert)\.events|($core_queues)(\..+)?)\$" \
    "^((listing|location|profile|wanted|messaging)\.events|($core_queues)(\..+)?)\$" \
    "^((listing|messaging|alert)\.events|($core_queues)(\..+)?)\$" >/dev/null

ensure_user shweeain_search_indexer "$RABBITMQ_SEARCH_INDEXER_PASSWORD"
rabbitmqctl -q set_permissions -p "$vhost" shweeain_search_indexer \
    "^((listing|location|profile|wanted|alert)\.events|($indexer_queues)(\..+)?)\$" \
    "^(alert\.events|($indexer_queues)(\..+)?)\$" \
    "^((listing|location|profile|wanted)\.events|($indexer_queues)(\..+)?)\$" >/dev/null

# Topology change of Phase 21: retry queues dead-letter into <queue>.requeue instead of the default exchange, and the
# broker refuses (406) to redeclare a queue with other arguments. Old retry queues (told apart by their arguments, so
# current ones are never touched) are removed when empty; the services declare them again. One that still holds messages
# is never deleted: its messages return to the main queue when their delay ends (at most minutes), so it is tried again.
old_retry_queues() {
    rabbitmqctl -q list_queues -p "$vhost" name arguments \
        | awk '$1 ~ /\.retry(\.[0-9]+(ms)?)?$/ && $0 !~ /\.requeue/ { print $1 }'
}

remove_old_retry_queues() {
    for queue in $(old_retry_queues); do
        if rabbitmqctl -q delete_queue -p "$vhost" --if-empty "$queue" >/dev/null 2>&1; then
            echo "shweeain: removed old retry queue $queue (its service declares it again)"
        fi
    done
}

remove_old_retry_queues
touch "$ready"
echo "shweeain: broker users shweeain_core and shweeain_search_indexer are ready on vhost $vhost"

# Old retry queues that still held messages: their service cannot start its consumer until they are gone.
tries=0
while [ -n "$(old_retry_queues)" ] && [ "$tries" -lt "${SHWEEAIN_RETRY_DRAIN_TRIES:-90}" ]; do
    [ "$tries" -gt 0 ] || echo "shweeain: waiting for old retry queues to drain: $(old_retry_queues | tr '\n' ' ')"
    tries=$((tries + 1))
    sleep 10
    remove_old_retry_queues
done
if [ -n "$(old_retry_queues)" ]; then
    echo "shweeain: old retry queues still hold messages; restart the broker once they are empty: $(old_retry_queues | tr '\n' ' ')" >&2
fi
