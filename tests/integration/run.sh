#!/usr/bin/env bash
set -euo pipefail

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.."
# Use disposable fixture credentials, never the developer's .env or shell credentials.
set -a
source ./.env.example
set +a
# Prevent Git Bash from converting paths intended for Linux containers.
export MSYS_NO_PATHCONV=1

project="rotten-potatoes-it-$$-$RANDOM"
compose() {
    docker compose --env-file .env.example -p "$project" -f compose.yaml -f tests/integration/compose.yaml --profile tools "$@"
}

cleanup() {
    local status=$?
    trap - EXIT
    if (( status != 0 )); then
        compose logs --tail=30 mysql mongo neo4j api || true
    fi
    if ! compose down --volumes; then
        status=1
    fi
    exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

compose up -d --wait --wait-timeout 60 mysql mongo neo4j
compose run --rm -T dev bash -ec '
    make mysql-users
    for script in database/mysql/changes/*.sql; do
        make db-apply "FILE=$script"
    done
'
compose exec -T mongo mongosh --quiet --nodb --file /opt/rotten-potatoes/mongodb-security/01_users_and_privileges.js
compose run --rm -T migrator
compose up -d --wait --wait-timeout 120 api
compose run --rm -T newman
