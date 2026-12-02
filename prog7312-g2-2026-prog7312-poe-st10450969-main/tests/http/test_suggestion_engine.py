import sys, time, random; import os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import concurrent.futures as cf
import lib
from lib import call, ok
A, Bm, C = "AA:BB:CC:00:50:01", "AA:BB:CC:00:50:02", "AA:BB:CC:00:50:03"
for mac, loc, cat in [(A, "Plant/Zone 1", "Power Consumption"), (Bm, "Plant/Zone 1", "Actuator"), (C, "Plant/Zone 1", "Power Consumption")]:
    s, r = call("POST", "/sensors", {"macAddress": mac, "location": loc, "category": cat}); assert s == 201, r
def send(mac, v): return call("POST", "/stream/ingest", {"mac": mac, "value": v, "unit": "u"})[1]["lane"]
def settle(): time.sleep(0.6)
def status(): return call("GET", "/stream/status")[1]
def sugg(): return call("GET", "/stream/suggestions")[1]
def cmd(mac, act): return call("POST", "/stream/commands", {"mac": mac, "action": act})
relay = lambda mac: call("GET", f"/stream/devices?q={mac}")[1][0]["relayState"]
def base(mac, n=10, centre=100, jitter=3):
    for _ in range(n): send(mac, centre + random.randint(-jitter, jitter)); time.sleep(0.03)
    settle()
# NOTE: this suite starts BEFORE anything has asked for suggestions, so it also proves the engine
# learns from alerts that happen before its first request (it is created at startup).
print("--- early warning (watch list): 2-3 standard deviations")
E = "AA:BB:CC:00:50:05"; call("POST", "/sensors", {"macAddress": E, "location": "Plant/Zone 2", "category": "Environmental"})
base(E, 12, 100, 0); send(E, 102.5); settle()
w = [x for x in sugg() if x["id"] == f"watch|{E}"]; ok("a device 2.5 st. dev. out is flagged as approaching its limit (before any fault)", len(w) == 1 and "approaching its limit" in w[0]["text"], w[0]["text"] if w else "")
ok("...and it is NOT a fault", E not in status()["activeFaults"])
send(E, 100); settle()

print("--- suggestion engine: learn, anticipate, execute, give feedback")
def incident_1():
    send(A, 400); settle()
    cmd(Bm, "ON"); cmd(Bm, "ON"); call("GET", f"/stream/devices?q={Bm}&track=true")
base(A, 6)
incident_1()
sg = sugg(); ids = [x["id"] for x in sg]
ok("during incident 1 there is an automated insight for the faulted device", f"insight|{A}|Critical" in ids)
chk = [x for x in sg if x["id"].startswith(f"check|{A}|{Bm}")]; ok("learned: 'went on to check B (3 of 3 times)'", len(chk) == 1 and "3 of 3 times" in chk[0]["text"], chk[0]["text"] if chk else sg)
exe = [x for x in sg if x["id"].startswith(f"cmd|{A}|{Bm}")]; ok("learned and EXECUTABLE: 'switched B ON (2 of 2 commands)'", len(exe) == 1 and exe[0]["action"] == "ON" and "2 of 2 commands" in exe[0]["text"], exe[0]["text"] if exe else "")
for _ in range(3): call("POST", "/stream/commands/undo")
ok("(undo is not recorded as a pattern, B is OFF again)", relay(Bm) == "OFF")
send(A, 101); settle(); ok("incident 1 resolves", A not in status()["activeFaults"])
send(A, 400); settle()
sg = sugg(); exe = [x for x in sg if x["id"].startswith(f"cmd|{A}|{Bm}")]
ok("INCIDENT 2: the executable suggestion appears immediately, before the operator does anything", len(exe) == 1 and exe[0]["action"] == "ON", exe[0]["text"] if exe else sg)
conf_before = exe[0]["confidence"]; sid = exe[0]["id"]
s, ap = call("POST", "/stream/suggestions/apply", {"id": sid, "target": exe[0]["target"], "action": exe[0]["action"]})
ok("applying it switches B ON through the normal command path", s == 200 and relay(Bm) == "ON" and ap["action"] == "ON")
ok("...so it is on the undo stack and can be reversed", call("POST", "/stream/commands/undo")[1]["action"] == "ON" and relay(Bm) == "OFF")
exe2 = [x for x in sugg() if x["id"] == sid]; ok("accepting it raised the pattern's confidence (feedback loop)", exe2 and exe2[0]["confidence"] >= conf_before, (conf_before, exe2[0]["confidence"] if exe2 else None))
s, e = call("POST", "/stream/suggestions/apply", {"id": "x", "target": Bm, "action": None}); ok("a non-command suggestion cannot be applied (400)", s == 400)
s, e = call("POST", "/stream/suggestions/apply", {"id": "x", "target": "AA:BB:CC:99:99:99", "action": "ON"}); ok("applying to an unknown device -> 404", s == 404)
cid = [x for x in sugg() if x["id"].startswith(f"check|{A}|{Bm}")][0]["id"]
for i in range(3): call("POST", "/stream/suggestions/dismiss", {"id": cid})
ok("dismissing a suggestion three times hides it", not any(x["id"] == cid for x in sugg()))
send(A, 101); settle()

print("--- alert correlation (which devices fail together)")
base(C, 8)
for _ in range(2):
    send(A, 400); time.sleep(0.4); send(C, 400); settle(); send(A, 101); send(C, 101); settle()
send(A, 400); settle()
co = [x for x in sugg() if x["id"] == f"co|{A}|{C}"]; ok("when A alerts, it warns that C usually alerts within a minute", len(co) == 1 and "within a minute" in co[0]["text"], co[0]["text"] if co else "")
s, p = call("GET", "/stream/patterns"); ok("learned patterns are inspectable", p["alertsSeen"] >= 4 and len(p["afterAlerts"]) >= 1 and len(p["alertsTogether"]) >= 1, {k: (len(v) if isinstance(v, list) else v) for k, v in p.items()})
print("\nFAILURES:", lib.FAILS)
