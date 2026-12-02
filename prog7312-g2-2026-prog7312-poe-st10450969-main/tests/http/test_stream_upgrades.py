import sys, time, random; import os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import concurrent.futures as cf
import lib
from lib import call, ok
A, Bm, C, D = "AA:BB:CC:00:20:01", "AA:BB:CC:00:20:02", "AA:BB:CC:00:20:03", "AA:BB:CC:00:20:04"
for mac, loc, cat in [(A, "Plant/Zone 1", "Power Consumption"), (Bm, "Plant/Zone 1", "Actuator"), (C, "Plant/Zone 1", "Power Consumption"), (D, "Plant/Zone 2", "Environmental")]:
    s, r = call("POST", "/sensors", {"macAddress": mac, "location": loc, "category": cat}); assert s == 201, r
def send(mac, v): return call("POST", "/stream/ingest", {"mac": mac, "value": v, "unit": "u"})[1]["lane"]
def settle(): time.sleep(0.6)
def status(): return call("GET", "/stream/status")[1]
def sugg(): return call("GET", "/stream/suggestions")[1]
def base(mac, n=10, centre=100, jitter=3):
    for _ in range(n): send(mac, centre + random.randint(-jitter, jitter)); time.sleep(0.03)
    settle()

print("--- fault lifecycle (sets): raise -> acknowledge -> resolve")
base(A); ok("baseline readings do not raise a fault", status()["activeFaults"] == [])
ok("a spike goes to the critical lane", send(A, 400) == "critical"); settle()
st = status(); ok("fault raised once and tracked in the active set", st["activeFaults"] == [A] and st["faultsRaised"] == 1 and st["acknowledgedFaults"] == [])
s, r = call("POST", f"/stream/faults/{A}/acknowledge"); ok("operator acknowledges it", s == 200)
s, r = call("POST", f"/stream/faults/{A}/acknowledge"); ok("acknowledging twice is refused (404)", s == 404)
s, r = call("POST", f"/stream/faults/{Bm}/acknowledge"); ok("acknowledging a device with no fault is refused (404)", s == 404)
st = status(); ok("it moves to the acknowledged set but is still active", st["acknowledgedFaults"] == [A] and st["activeFaults"] == [A])
ok("a normal reading resolves the fault", send(A, 101) == "standard"); settle()
st = status(); ok("active and acknowledged sets are cleared; resolved counter is 1", st["activeFaults"] == [] and st["acknowledgedFaults"] == [] and st["faultsResolved"] == 1)
s, f = call("GET", "/stream/faults"); ev = [e["event"] for e in f["timeline"]]
ok("timeline (newest first) shows Resolved, Acknowledged, Raised", ev[:3] == ["Resolved", "Acknowledged", "Raised"], ev)
ok("timeline is strictly ordered by time", [e["at"] for e in f["timeline"]] == sorted((e["at"] for e in f["timeline"]), reverse=True))

print("--- duplicate suppression: a burst of critical packets is ONE fault")
raised_before = status()["faultsRaised"]; dup_before = status()["duplicatesSuppressed"]
base(D, centre=100, jitter=1)
with cf.ThreadPoolExecutor(8) as ex: lanes = list(ex.map(lambda i: send(D, 5000 + i), range(8)))
settle()
st = status(); ok("8 critical packets from one device create exactly one new fault", st["faultsRaised"] == raised_before + 1 and st["activeFaults"] == [D], (st["faultsRaised"], st["activeFaults"]))
ok("the other 7 are counted as suppressed duplicates", st["duplicatesSuppressed"] - dup_before == 7, st["duplicatesSuppressed"] - dup_before)
send(D, 100); settle(); ok("one normal reading closes it", D not in status()["activeFaults"])

print("--- a fault cannot hide itself, but a persistent new level is accepted after 10 readings")
F = "AA:BB:CC:00:20:06"; call("POST", "/sensors", {"macAddress": F, "location": "Plant/Zone 2", "category": "Environmental"})
base(F, 12, 100, 1)
res = []
for i in range(5):
    res.append(send(F, 900)); time.sleep(0.05); settle()
ok("5 identical high readings in a row are ALL critical (the first does not become the baseline)", res == ["critical"] * 5, res)
ok("the fault is still active after 5 repeats", F in status()["activeFaults"])
for i in range(20): res.append(send(F, 900)); time.sleep(0.05)
settle()
ok("after the level persists for 10+ readings it is accepted as the new normal", res[-1] == "standard" and F not in status()["activeFaults"], res[-6:])
s, f = call("GET", "/stream/faults"); ok("the timeline records that fault being resolved", any(e["mac"] == F and e["event"] == "Resolved" for e in f["timeline"]))

print("--- priority lane latency (the critical lane wakes the worker at once)")
base(Bm, 12, 50, 2)
for _ in range(15): send(Bm, 50); time.sleep(0.11)
settle()
crit_waits = []
for _ in range(6):
    send(Bm, 5000 + random.randint(0, 100)); time.sleep(0.45); send(Bm, 50); time.sleep(0.3)
settle()
lat = status()["latency"]; print("     latency:", lat)
ok("critical packets waited far less than standard ones", lat["critical"]["processed"] >= 3 and lat["critical"]["averageWaitMs"] < lat["standard"]["averageWaitMs"], (lat["critical"]["averageWaitMs"], lat["standard"]["averageWaitMs"]))
ok("critical average wait is a few milliseconds (< 40 ms)", lat["critical"]["averageWaitMs"] < 40, lat["critical"]["averageWaitMs"])

print("--- undo AND redo (two stacks)")
def cmd(mac, act): return call("POST", "/stream/commands", {"mac": mac, "action": act})
cmd(C, "ON"); cmd(C, "OFF"); st = status(); ok("two commands on the undo stack", st["undoDepth"] >= 2)
s, u = call("POST", "/stream/commands/undo"); ok("undo pops OFF and restores ON", u["action"] == "OFF" and u["previousState"] == "ON")
relay = lambda mac: call("GET", f"/stream/devices?q={mac}")[1][0]["relayState"]
ok("relay is back to ON", relay(C) == "ON"); ok("redo stack now has 1", status()["redoDepth"] == 1)
s, rd = call("POST", "/stream/commands/redo"); ok("redo re-applies OFF", rd["action"] == "OFF" and relay(C) == "OFF" and status()["redoDepth"] == 0)
call("POST", "/stream/commands/undo"); cmd(C, "ON"); ok("a new command clears the redo history", status()["redoDepth"] == 0 and call("POST", "/stream/commands/redo")[0] == 404)
for _ in range(10): call("POST", "/stream/commands/undo")
ok("undo on an empty stack -> 404", call("POST", "/stream/commands/undo")[0] == 404)

print("--- timeline served from the AVL archive")
s, h = call("GET", f"/stream/devices/{A}/history?limit=5"); s2, summary = call("GET", f"/archive/{A}/summary")
ok("history returns the newest 5 readings, oldest first", len(h) == 5 and [x["timestamp"] for x in h] == sorted(x["timestamp"] for x in h))
ok("the archive holds every packet the pipeline processed for that device", summary["count"] >= 12, summary["count"])
s, r = call("POST", f"/sensors/{D}/reading", {"value": 21.5, "unit": "u"}) if False else (0, 0)

print("\nFAILURES:", lib.FAILS)
