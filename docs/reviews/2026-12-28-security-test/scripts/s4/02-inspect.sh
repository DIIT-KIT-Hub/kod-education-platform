#!/bin/bash
# S4: hardening matrix for every running container. Read-only.
set +e
cd /root/odc/deploy/stack
for c in $(docker ps --format '{{.Names}}' | sort); do
  echo "########## $c ##########"
  docker inspect "$c" --format '
User: {{.Config.User}}
Privileged: {{.HostConfig.Privileged}}
CapAdd: {{.HostConfig.CapAdd}}
CapDrop: {{.HostConfig.CapDrop}}
SecurityOpt: {{.HostConfig.SecurityOpt}}
ReadonlyRootfs: {{.HostConfig.ReadonlyRootfs}}
PidMode: {{.HostConfig.PidMode}}
IpcMode: {{.HostConfig.IpcMode}}
NetworkMode: {{.HostConfig.NetworkMode}}
UsernsMode: {{.HostConfig.UsernsMode}}
CgroupParent: {{.HostConfig.CgroupParent}}
PidsLimit: {{.HostConfig.PidsLimit}}
Memory: {{.HostConfig.Memory}}
NanoCpus: {{.HostConfig.NanoCpus}}
RestartPolicy: {{.HostConfig.RestartPolicy.Name}}
Init: {{.HostConfig.Init}}
Devices: {{.HostConfig.Devices}}
Ports: {{.NetworkSettings.Ports}}
Networks: {{range $k,$v := .NetworkSettings.Networks}}{{$k}}({{$v.IPAddress}}) {{end}}'
  echo "--- Mounts (src -> dst RW) ---"
  docker inspect "$c" --format '{{range .Mounts}}{{.Type}} {{.Source}} -> {{.Destination}} RW={{.RW}}{{println}}{{end}}'
  echo "--- Tmpfs ---"
  docker inspect "$c" --format '{{.HostConfig.Tmpfs}}'
  echo "--- SecurityOpt detail (seccomp/apparmor) ---"
  docker inspect "$c" --format '{{json .HostConfig.SecurityOpt}}'
  echo "--- AppArmorProfile ---"
  docker inspect "$c" --format '{{.AppArmorProfile}}'
  echo
done
