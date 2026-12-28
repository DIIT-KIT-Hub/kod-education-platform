#!/bin/bash
# S4 RabbitMQ read-only enumeration inside the container.
set +e
cd /root/odc/deploy/stack
ex() { docker compose exec -T rabbitmq sh -c "$1" 2>&1; }
echo "== users + tags =="; ex "rabbitmqctl -q list_users"
echo; echo "== vhosts =="; ex "rabbitmqctl -q list_vhosts"
echo; echo "== permissions (vhost odc) =="; ex "rabbitmqctl -q list_permissions -p odc"
echo; echo "== topic permissions =="; ex "rabbitmqctl -q list_topic_permissions -p odc"
echo; echo "== exchanges =="; ex "rabbitmqctl -q list_exchanges -p odc name type durable"
echo; echo "== queues (name type messages) =="; ex "rabbitmqctl -q list_queues -p odc name type messages arguments"
echo; echo "== enabled plugins (file) =="; cat /root/odc/deploy/stack/rabbitmq/enabled_plugins 2>&1
echo; echo "== active plugins =="; ex "rabbitmq-plugins list -e"
echo; echo "== listeners (ports/protocols) =="; ex "rabbitmqctl -q listeners 2>/dev/null || rabbitmqctl -q status | grep -iA20 listeners"
echo; echo "== default guest present? =="; ex "rabbitmqctl -q list_users | grep -i guest || echo 'no guest'"
echo; echo "== rabbitmq.conf (90-odc) =="; cat /root/odc/deploy/stack/rabbitmq/rabbitmq.conf 2>&1
