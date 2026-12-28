set +e
cd /root/odc/deploy/stack
echo "== docker top processing (leftover soffice/tesseract/pdftoppm?) =="
docker top odc-stack-processing-1 -o pid,ppid,user,comm 2>&1 | head -40
echo; echo "== /work contents (should be empty between runs) =="
docker compose exec -T processing sh -c 'ls -la /work/ 2>&1; echo "--- /work/odc-processing ---"; ls -la /work/odc-processing 2>&1; echo "--- /tmp ---"; ls -la /tmp/ 2>&1' 2>&1
echo; echo "== processing mem/pids now =="
docker stats --no-stream --format '{{.Name}} mem={{.MemUsage}} pids={{.PIDs}}' odc-stack-processing-1 2>&1
echo; echo "== processing container: software versions =="
docker compose exec -T processing sh -c 'soffice --version 2>/dev/null | head -1; tesseract --version 2>&1 | head -1; pdftoppm -v 2>&1 | head -1; dotnet --info 2>/dev/null | grep -iE "Version:|Microsoft.AspNetCore" | head -3' 2>&1
