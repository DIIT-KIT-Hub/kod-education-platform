#!/bin/bash
# S4 reachability matrix. Throwaway odc:stack containers on each stack network, TCP-connect only (no data sent).
# Never targets the internet or Windows 5432 (RULES rule 1). Host reachability tested only against the WSL host
# stub resolver 10.255.255.254:53 (the machine itself), connect only.
set +e
IMG=odc:stack
# target list: label host port
TARGETS="
web_edge:172.30.97.20:8080
web_proc:172.23.0.4:8080
web_bus:172.20.0.5:8080
web_live:172.21.0.5:8080
web_scan:172.29.0.3:8080
auth_edge:172.30.97.30:8080
auth_bus:172.20.0.3:8080
auth_live:172.21.0.3:8080
authlink:172.30.96.30:8444
rabbitmq_5671:172.20.0.2:5671
rabbitmq_5672:172.20.0.2:5672
rabbitmq_15672:172.20.0.2:15672
rabbitmq_15692:172.20.0.2:15692
rabbitmq_25672:172.20.0.2:25672
rabbitmq_4369:172.20.0.2:4369
valkey_6379:172.21.0.2:6379
processing_8443:172.23.0.2:8443
clamd_3310:172.29.0.2:3310
wslhost_dns:10.255.255.254:53
dockerdns:127.0.0.11:53
"

probe_cmd='for t in '"$(echo $TARGETS)"'; do l=${t%%:*}; hp=${t#*:}; h=${hp%:*}; p=${hp#*:}; if timeout 3 bash -c "exec 3<>/dev/tcp/$h/$p" 2>/dev/null; then echo "OPEN  $l ($h:$p)"; else echo "---   $l ($h:$p)"; fi; done'

for net in edge auth-link bus live proc scan egress-web egress-auth egress-worker egress-av; do
  echo "########## vantage network: $net ##########"
  docker run --rm --network "odc-stack_$net" --memory 128m --user 1654 --entrypoint /bin/bash "$IMG" -c "$probe_cmd" 2>&1
  echo
done
