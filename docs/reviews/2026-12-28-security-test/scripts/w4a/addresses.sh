#!/bin/bash
# In which fields of the log do addresses stand? Field names and templates only, never the address.
cd /root/odc/deploy/stack; for s in web auth worker; do docker compose exec -T $s sh -c 'cat $(find /var/log /var/lib/odc -name "*.log" 2>/dev/null)' > /tmp/w4a-l 2>/dev/null; echo "$s:"
grep -aE '[A-Za-z0-9._%+-]+(@|%40)[A-Za-z0-9.-]+\.[a-z]{2,}' /tmp/w4a-l | python3 -c '
import sys,json,re,collections
c=collections.Counter()
for l in sys.stdin:
  try: d=json.loads(l)
  except Exception: c["not json"]+=1; continue
  k=[a for a,v in d.items() if re.search(r"[\w.%+-]+(@|%40)[\w.-]+\.[a-z]{2,}",json.dumps(v))]
  c[(d.get("@l","Information"),d.get("SourceContext","")[-40:],d.get("@mt","")[:70],tuple(k),re.sub(r"[\w.%+-]+(@|%40)[\w.-]+","<address>",str(d.get("RequestPath",""))+"|"+str(d.get("UserAgent","")))[:90])]+=1
for k,n in c.most_common(8): print("  ",n,k)'; done; rm -f /tmp/w4a-l
docker compose exec -T proxy sh -c 'grep -rn "client_header_timeout\|default_server\|listen 443\|include" /etc/nginx/nginx.conf /etc/nginx/conf.d /tmp/*.conf 2>/dev/null' | head; docker compose exec -T proxy nginx -T 2>/dev/null | grep -nE "client_header_timeout|default_server|listen .*443|server_name |ssl_reject" | head -20
docker compose logs db 2>&1 | grep -c "DETAIL:"; docker compose logs db 2>&1 | grep "DETAIL:" | sed -E 's/=\(.*\)/=(…)/; s/^.*DETAIL/DETAIL/' | sort | uniq -c | head -5
