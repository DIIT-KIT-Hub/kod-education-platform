#!/usr/bin/env python3
"""s1 raw TLS request sender. Sends exact bytes to 127.0.0.1:443 over TLS (SNI cabinet.test),
reads the response (bounded), prints status/headers and a short body preview. No secrets handled.
Usage: python3 raw.py <case>   where case is a function name below, or 'all'.
"""
import socket, ssl, sys, time

HOST = "cabinet.test"
IP = "127.0.0.1"
PORT = 443
CA = "/root/odc-state/ca/site-ca.crt"

def ctx():
    c = ssl.create_default_context(cafile=CA)
    return c

def send_raw(data: bytes, read_timeout=6.0, read_bytes=65536, close_after=False):
    """Open a TLS connection, send data verbatim, read what comes back."""
    c = ctx()
    raw = socket.create_connection((IP, PORT), timeout=8)
    s = c.wrap_socket(raw, server_hostname=HOST)
    s.settimeout(read_timeout)
    s.sendall(data)
    chunks = []
    total = 0
    try:
        while total < read_bytes:
            b = s.recv(4096)
            if not b:
                break
            chunks.append(b)
            total += len(b)
    except (socket.timeout, ssl.SSLError, ConnectionResetError, OSError):
        pass
    try:
        s.close()
    except OSError:
        pass
    return b"".join(chunks)

def show(name, resp: bytes, preview=400):
    if not resp:
        print(f"[{name}] <no bytes / connection closed/reset>")
        return
    head, _, body = resp.partition(b"\r\n\r\n")
    lines = head.split(b"\r\n")
    statusline = lines[0].decode("latin1", "replace") if lines else ""
    # how many response status lines appear (pipelining/smuggling → more than one)
    import re
    n_status = len(re.findall(rb"HTTP/1\.[01] \d\d\d", resp))
    print(f"[{name}] status={statusline!r} responses_in_stream={n_status} bytes={len(resp)}")
    interesting = [l.decode("latin1","replace") for l in lines[1:] if re.match(
        rb"(?i)(server|date|connection|content-length|transfer-encoding|location|content-type|x-|strict|retry-after|cache-control|allow):", l)]
    for l in interesting[:14]:
        print("    " + l)
    if body[:preview].strip():
        print("    body: " + body[:preview].decode("latin1","replace").replace("\n","\\n"))

# ---- cases ----
def m(method, path="/", extra=""):
    return (f"{method} {path} HTTP/1.1\r\nHost: {HOST}\r\n{extra}Connection: close\r\n\r\n").encode()

def c_trace():   show("TRACE", send_raw(m("TRACE")))
def c_connect(): show("CONNECT", send_raw(f"CONNECT {HOST}:443 HTTP/1.1\r\nHost: {HOST}\r\nConnection: close\r\n\r\n".encode()))
def c_propfind():show("PROPFIND", send_raw(m("PROPFIND")))
def c_options(): show("OPTIONS", send_raw(m("OPTIONS", "/api/v1/auth/context")))
def c_garbage(): show("FOOBAR-method", send_raw(m("FOOBAR")))
def c_track():   show("TRACK", send_raw(m("TRACK")))
def c_delete_root(): show("DELETE /", send_raw(m("DELETE")))

def c_http10():  show("HTTP/1.0-no-host", send_raw(b"GET / HTTP/1.0\r\n\r\n"))
def c_http09():  show("HTTP/0.9", send_raw(b"GET /\r\n"))
def c_absform(): show("absolute-URI", send_raw(f"GET https://evil.test/ HTTP/1.1\r\nHost: {HOST}\r\nConnection: close\r\n\r\n".encode()))
def c_absform_self(): show("absolute-URI-self", send_raw(f"GET https://{HOST}/api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nConnection: close\r\n\r\n".encode()))

def c_host_evil():  show("Host: evil.test", send_raw(b"GET / HTTP/1.1\r\nHost: evil.test\r\nConnection: close\r\n\r\n"))
def c_host_dup():   show("dup Host", send_raw(f"GET / HTTP/1.1\r\nHost: {HOST}\r\nHost: evil.test\r\nConnection: close\r\n\r\n".encode()))
def c_host_port():  show("Host:name:badport", send_raw(f"GET / HTTP/1.1\r\nHost: {HOST}:1\r\nConnection: close\r\n\r\n".encode()))
def c_no_host():    show("no Host (1.1)", send_raw(b"GET / HTTP/1.1\r\nConnection: close\r\n\r\n"))

def c_xfh():     show("X-Forwarded-Host", send_raw(f"GET / HTTP/1.1\r\nHost: {HOST}\r\nX-Forwarded-Host: evil.test\r\nConnection: close\r\n\r\n".encode()))
def c_xfp():     show("X-Forwarded-Proto-http", send_raw(f"GET /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nX-Forwarded-Proto: http\r\nConnection: close\r\n\r\n".encode()))
def c_xff():     show("X-Forwarded-For spoof", send_raw(f"GET /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nX-Forwarded-For: 10.9.9.9, 8.8.8.8\r\nConnection: close\r\n\r\n".encode()))
def c_forwarded():show("Forwarded header", send_raw(f"GET /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nForwarded: for=1.2.3.4;host=evil.test;proto=http\r\nConnection: close\r\n\r\n".encode()))

def c_fold():    show("header folding (obs-fold)", send_raw(f"GET / HTTP/1.1\r\nHost: {HOST}\r\nX-Test: a\r\n b\r\nConnection: close\r\n\r\n".encode()))
def c_bighdr():  show("oversized header", send_raw((f"GET / HTTP/1.1\r\nHost: {HOST}\r\nX-Big: " + "A"*70000 + "\r\nConnection: close\r\n\r\n").encode()))
def c_bigurl():  show("oversized URL", send_raw((f"GET /" + "A"*40000 + " HTTP/1.1\r\nHost: {0}\r\nConnection: close\r\n\r\n".format(HOST)).encode()))
def c_manyhdr(): show("many headers", send_raw((f"GET / HTTP/1.1\r\nHost: {HOST}\r\n" + "".join(f"X-H{i}: v\r\n" for i in range(2000)) + "Connection: close\r\n\r\n").encode()))

# smuggling / desync
def c_clte():
    # CL.TE: nginx uses Content-Length? Kestrel uses TE? classic test
    body = "0\r\n\r\nGET /admin HTTP/1.1\r\nHost: "+HOST+"\r\n\r\n"
    req = (f"POST /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nContent-Length: {len(body)}\r\nTransfer-Encoding: chunked\r\n\r\n{body}").encode()
    show("CL.TE", send_raw(req))
def c_tecl():
    body = "5c\r\nGPOST / HTTP/1.1\r\nHost: "+HOST+"\r\nContent-Length: 15\r\n\r\nx=1\r\n0\r\n\r\n"
    req = (f"POST /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nContent-Length: 4\r\nTransfer-Encoding: chunked\r\n\r\n{body}").encode()
    show("TE.CL", send_raw(req))
def c_tete():
    # TE obfuscation: duplicate/obfuscated Transfer-Encoding
    req = (f"POST /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nTransfer-Encoding: chunked\r\nTransfer-Encoding: x\r\nContent-Length: 6\r\n\r\n0\r\n\r\n").encode()
    show("TE.TE-dup", send_raw(req))
def c_te_space():
    req = (f"POST /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nTransfer-Encoding : chunked\r\nContent-Length: 6\r\n\r\n0\r\n\r\n").encode()
    show("TE-space-in-name", send_raw(req))
def c_cl0():
    # CL.0: body smuggled; does a GET endpoint ignore CL body and leave it for next request?
    smug = "GET /nonexistent-smuggled HTTP/1.1\r\nHost: "+HOST+"\r\nConnection: close\r\n\r\n"
    req = (f"GET /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nContent-Length: {len(smug)}\r\n\r\n{smug}").encode()
    show("CL.0", send_raw(req))
def c_dup_cl():
    req = (f"POST /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nContent-Length: 0\r\nContent-Length: 20\r\nConnection: close\r\n\r\n").encode()
    show("dup Content-Length", send_raw(req))

def c_pipeline():
    req = (f"GET /health/live HTTP/1.1\r\nHost: {HOST}\r\nGET /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nConnection: close\r\n\r\n").encode()
    show("pipeline-malformed", send_raw(req))
def c_pipeline_ok():
    req = (f"GET /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\n\r\nGET /api/v1/auth/context HTTP/1.1\r\nHost: {HOST}\r\nConnection: close\r\n\r\n").encode()
    show("pipeline-2req", send_raw(req))

CASES = [n[2:] for n in dir() if n.startswith("c_")]

def main():
    which = sys.argv[1] if len(sys.argv) > 1 else "all"
    names = CASES if which == "all" else which.split(",")
    for nm in names:
        fn = globals().get("c_"+nm)
        if not fn:
            print(f"?? unknown case {nm}")
            continue
        try:
            fn()
        except Exception as e:
            print(f"[{nm}] EXC {type(e).__name__}: {e}")
        time.sleep(0.15)

if __name__ == "__main__":
    main()
