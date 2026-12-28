#!/bin/bash
set +e
cd /root/odc/deploy/stack
echo "===== proxy: nginx -T (effective, key directives only) ====="
docker compose exec -T proxy nginx -T 2>&1 | grep -nE 'server_name|listen |proxy_pass|proxy_set_header|location |limit_req|limit_conn|client_max_body|proxy_read_timeout|ssl_protocols|ssl_reject|add_header|resolver|upstream|server 172|return 50|return 30|return 44|maintenance|proxy_intercept|real_ip|proxy_http_version|keepalive' | head -120

echo; echo "===== proxy: maintenance switch dir perms (mounted ro) ====="
docker compose exec -T proxy sh -c 'ls -la /etc/nginx/odc-switch/ 2>&1; ls -la /etc/nginx/odc/ 2>&1; id' 2>&1

echo; echo "===== proxy: can workers read /etc/ssl/odc key? (should be root-only) ====="
docker compose exec -T proxy sh -c 'ls -la /etc/ssl/odc/ 2>&1; ps -o user,comm -ax 2>/dev/null | head -8' 2>&1

echo; echo "===== IMAGE odc:stack: user, shells/tools, os ====="
docker run --rm --entrypoint sh odc:stack -c 'id; echo "--os--"; cat /etc/os-release | head -2; echo "--tools--"; for t in bash sh curl wget apt apt-get dpkg gcc cc make python3 perl nc ncat socat openssl git; do command -v $t >/dev/null 2>&1 && echo "present: $t"; done; echo "--setuid files--"; find / -perm -4000 -type f 2>/dev/null | head' 2>&1

echo; echo "===== IMAGE odc:stack history (look for baked secrets / ARG leaks) ====="
docker history --no-trunc odc:stack 2>&1 | grep -iE 'password|secret|key|token|ARG|ENV .*(PASS|SECRET|KEY|TOKEN)' | head -20
echo "(if nothing above, no secret-looking layers)"

echo; echo "===== IMAGE odc-processing:stack: user, tools ====="
docker run --rm --entrypoint sh odc-processing:stack -c 'id; for t in bash curl wget apt dpkg gcc python3 nc openssl soffice tesseract; do command -v $t >/dev/null 2>&1 && echo "present: $t"; done' 2>&1

echo; echo "===== base image digests in use ====="
docker inspect odc:stack --format 'odc image created: {{.Created}}' 2>&1
docker inspect odc-processing:stack --format 'processing image created: {{.Created}}' 2>&1
