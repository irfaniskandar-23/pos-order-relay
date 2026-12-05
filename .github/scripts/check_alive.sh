#!/usr/bin/env bash
# The alive check after a deploy (ADR-0025 §7): waits until the app answers /alive with the build just
# deployed, so an old build still answering doesn't count. A free F1 app restarts after a deploy and can
# take a minute or two to wake, so it tries for up to 5 minutes.
# Usage: check_alive.sh <app's host name> <commit SHA>
set -uo pipefail
# An empty host name or commit is a bug in the workflow, not a sleeping app: fail now, not in 5 minutes.
if [ -z "${1:-}" ] || [ -z "${2:-}" ]; then
    echo "::error::check_alive.sh needs the app's host name and the commit, and got '${1:-}' and '${2:-}'."
    exit 1
fi
url="https://$1/alive"
commit=$2

for attempt in $(seq 1 30); do
    answer=$(curl --silent --max-time 20 "$url")
    # The answer looks like {"status":"Healthy","version":"1.0.0+<commit>"}.
    if jq --exit-status --arg commit "$commit" \
        '.status == "Healthy" and (.version | endswith("+" + $commit))' <<< "$answer" > /dev/null 2>&1; then
        echo "Alive: $url answered $answer"
        exit 0
    fi
    echo "Try $attempt: $url answered '${answer:-nothing}'. Trying again in 10 seconds."
    sleep 10
done

echo "::error::$url didn't answer with build $commit within 5 minutes."
exit 1
