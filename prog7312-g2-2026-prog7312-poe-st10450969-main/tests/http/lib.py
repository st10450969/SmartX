import json, time, urllib.request, urllib.error
B = "http://localhost:5279/api"
FAILS = 0
def call(method, path, body=None):
    req = urllib.request.Request(B + path, method=method, data=json.dumps(body).encode() if body is not None else None, headers={"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req) as r:
            raw = r.read(); return r.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read()
        try: return e.code, json.loads(raw)
        except Exception: return e.code, raw.decode()
def ok(name, cond, extra=""):
    global FAILS
    print(("PASS  " if cond else "FAIL  ") + name + (" " + str(extra) if extra != "" else ""))
    if not cond: FAILS += 1
