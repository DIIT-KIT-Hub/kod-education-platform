#!/bin/sh
# Deletes state/: the private authority, every password and key of the stack. For a machine of tests:
#
#   docker compose down --volumes
#   sh stack-reset.sh --yes            (as root on Linux: the files belong to the containers' accounts)
#
# Refused while a container or a volume of the stack exists: a database whose passwords are gone and files whose key is
# gone open for nobody. ODC_STATE names the folder when it is not the one beside this script.
set -eu

here="$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)"
state="${ODC_STATE:-$here/state}"

if [ "${1:-}" != --yes ] || [ "$#" -ne 1 ]; then
    echo "Usage: stack-reset.sh --yes" >&2
    echo "Deletes $state: every password, key and certificate of the stack. This cannot be undone." >&2
    exit 2
fi

if [ ! -d "$state" ]; then
    echo "There is no $state: nothing to delete."
    exit 0
fi

if [ ! -f "$state/.odc-stack-state" ]; then
    echo "$state was not made by stack-setup.sh: nothing was deleted." >&2
    exit 2
fi

label=label=com.docker.compose.project=odc-stack
if ! containers="$(docker ps --all --quiet --filter "$label")" || ! volumes="$(docker volume ls --quiet --filter "$label")"; then
    echo "Docker does not answer, so nobody knows whether the stack is down: nothing was deleted." >&2
    exit 1
fi

if [ -n "$containers" ]; then
    echo "The stack has containers: docker compose down first. Nothing was deleted." >&2
    exit 1
fi

if [ -n "$volumes" ]; then
    echo "The stack has volumes, which only these passwords and keys open: docker compose down --volumes deletes them, with every document in them. Nothing was deleted." >&2
    exit 1
fi

rm -rf -- "$state"
echo "Deleted: $state"
