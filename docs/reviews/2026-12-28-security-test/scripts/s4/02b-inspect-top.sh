#!/bin/bash
set +e
cd /root/odc/deploy/stack
echo "NAME USER RORoot CAP_ADD NNP PIDS MEM_MB CPUs RESTART NETMODE priv drop"
for c in $(docker ps --format '{{.Names}}' | sort); do
  docker inspect "$c" --format '{{.Name}}|{{.Config.User}}|{{.HostConfig.ReadonlyRootfs}}|{{.HostConfig.CapAdd}}|{{index .HostConfig.SecurityOpt 0}}|{{.HostConfig.PidsLimit}}|{{.HostConfig.Memory}}|{{.HostConfig.NanoCpus}}|{{.HostConfig.RestartPolicy.Name}}|{{.HostConfig.NetworkMode}}|{{.HostConfig.Privileged}}|{{.HostConfig.CapDrop}}'
done | awk -F'|' '{ mem=$7/1048576; cpu=$8/1e9; gsub(/^\//,"",$1); printf "%-26s %-10s %-10s %-22s %-20s %-6s %-7.0f %-5.1f %-9s %s priv=%s drop=%s\n",$1,$2,$3,$4,$5,$6,mem,cpu,$9,$10,$11,$12 }'
echo
echo "=== AppArmor + seccomp per container ==="
for c in $(docker ps --format '{{.Names}}' | sort); do
  aa=$(docker inspect "$c" --format '{{.AppArmorProfile}}')
  so=$(docker inspect "$c" --format '{{json .HostConfig.SecurityOpt}}')
  printf '%-26s apparmor=[%s] secopt=%s\n' "$c" "$aa" "$so"
done
echo
echo "=== host: apparmor + docker seccomp default present? ==="
cat /sys/module/apparmor/parameters/enabled 2>&1 || echo "no apparmor module"
docker info --format 'SecurityOptions: {{.SecurityOptions}}' 2>&1
