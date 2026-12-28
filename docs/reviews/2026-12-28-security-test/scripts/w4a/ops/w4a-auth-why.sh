#!/bin/bash
cd /root/odc/deploy/stack || exit 1
cid="$(docker ps -a --filter name=odc-stack-auth-1 -q)"
echo "RestartPolicy + RestartCount + FinishedAt:"
docker inspect "$cid" --format 'policy={{.HostConfig.RestartPolicy.Name}} max={{.HostConfig.RestartPolicy.MaximumRetryCount}} restarts={{.RestartCount}} finished={{.State.FinishedAt}} oom={{.State.OOMKilled}} exit={{.State.ExitCode}}'
echo "--- last 15 log lines of auth ---"
docker logs "$cid" 2>&1 | tail -15
echo "--- docker events for auth in last 5m ---"
docker events --since 6m --until 1s --filter container=odc-stack-auth-1 --format '{{.Time}} {{.Status}}' 2>&1 | tail -20
