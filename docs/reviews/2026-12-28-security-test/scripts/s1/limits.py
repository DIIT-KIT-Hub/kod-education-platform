#!/usr/bin/env python3
"""s1 proxy-limit probes: a short rate-limit burst (to capture the 429 shape), the 413 body cap,
and a brief slowloris. Kept small to not disturb other streams. No secrets."""
import socket, ssl, sys, time, re

HOST="cabinet.test"; IP="127.0.0.1"; PORT=443; CA="/root/odc-state/ca/site-ca.crt"
def ctx(): return ssl.create_default_context(cafile=CA)
def conn(timeout=8):
    raw=socket.create_connection((IP,PORT),timeout=timeout)
    s=ctx().wrap_socket(raw,server_hostname=HOST); return s

def burst(n=380, path="/favicon.svg"):
    """Pipeline n GETs on one keep-alive TLS conn; count statuses, show first 429 body."""
    s=conn(); s.settimeout(12)
    req=("".join(f"GET {path} HTTP/1.1\r\nHost: {HOST}\r\n\r\n" for _ in range(n-1))
         + f"GET {path} HTTP/1.1\r\nHost: {HOST}\r\nConnection: close\r\n\r\n").encode()
    t0=time.time(); s.sendall(req)
    buf=b""
    try:
        while True:
            b=s.recv(65536)
            if not b: break
            buf+=b
    except (socket.timeout,OSError): pass
    s.close()
    dt=time.time()-t0
    codes=re.findall(rb"HTTP/1\.[01] (\d\d\d)",buf)
    from collections import Counter
    c=Counter(x.decode() for x in codes)
    print(f"[burst] sent={n} path={path} got_responses={len(codes)} in {dt:.2f}s status_counts={dict(c)}")
    # first 429 block
    m=re.search(rb"HTTP/1\.[01] 429.*?(\r\n\r\n.{0,400})", buf, re.S)
    if m:
        blk=buf[m.start():m.start()+600].decode("latin1","replace").replace("\r","")
        print("  first-429:\n    "+blk.replace("\n","\n    "))
    else:
        print("  no 429 seen (burst below threshold or spread over >1s)")

def body413(size_mb=60):
    """Send a POST with a body larger than the 51m proxy cap to a small endpoint."""
    s=conn(); s.settimeout(15)
    n=size_mb*1024*1024
    head=(f"POST /api/v1/auth/login HTTP/1.1\r\nHost: {HOST}\r\nContent-Type: application/json\r\n"
          f"Content-Length: {n}\r\nConnection: close\r\n\r\n").encode()
    s.sendall(head)
    chunk=b"A"*(256*1024); sent=0; resp=b""
    try:
        while sent<n:
            s.sendall(chunk); sent+=len(chunk)
            # peek for early rejection
            s.setblocking(False)
            try:
                r=s.recv(4096)
                if r: resp+=r
                if resp: break
            except (BlockingIOError,ssl.SSLWantReadError): pass
            finally: s.setblocking(True)
            if sent>5*1024*1024 and not resp:  # stop early once we've shown it keeps/stops accepting
                break
    except (OSError,ssl.SSLError) as e:
        resp+=f"<send aborted after {sent} bytes: {type(e).__name__}>".encode()
    try:
        s.settimeout(5)
        while True:
            r=s.recv(4096)
            if not r: break
            resp+=r
    except (OSError,ssl.SSLError): pass
    s.close()
    line=resp.split(b"\r\n")[0].decode("latin1","replace") if resp else "<none>"
    print(f"[413] declared={size_mb}MB sent={sent} first_line={line!r}")
    hdrs=re.findall(rb"(?i)(connection|content-length|retry-after|content-type): [^\r\n]+",resp)
    for h in hdrs[:6]: print("    "+h.decode("latin1"))
    print("    body: "+resp.partition(b"\r\n\r\n")[2][:200].decode("latin1","replace").replace("\n","\\n"))

def slowloris(secs=12):
    """Open a few conns, drip header bytes slowly; see when the proxy times out (client_header_timeout 15s)."""
    conns=[]
    for i in range(3):
        s=conn(); s.settimeout(secs+10)
        s.sendall(f"GET / HTTP/1.1\r\nHost: {HOST}\r\n".encode()); conns.append(s)
    t0=time.time(); results=[]
    for i,s in enumerate(conns):
        try:
            while time.time()-t0<secs:
                s.sendall(f"X-Drip-{i}: {int(time.time())}\r\n".encode()); time.sleep(3)
            s.sendall(b"\r\n")  # finish
            s.settimeout(5); resp=s.recv(200)
            results.append((i,"survived -> "+resp.split(b'\r\n')[0].decode('latin1','replace')))
        except (OSError,ssl.SSLError) as e:
            results.append((i,f"closed by server after {time.time()-t0:.0f}s: {type(e).__name__}"))
        finally:
            try: s.close()
            except OSError: pass
    for i,r in results: print(f"[slowloris] conn{i}: {r}")

if __name__=="__main__":
    which=sys.argv[1] if len(sys.argv)>1 else "all"
    if which in("all","burst"): burst(int(sys.argv[2]) if len(sys.argv)>2 else 380)
    if which in("all","body413"): body413()
    if which in("all","slowloris"): slowloris()
