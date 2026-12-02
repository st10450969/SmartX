# HTTP integration tests

Plain Python 3 (standard library only). Each script talks to a running API at `http://localhost:5279`.

**Restart the API before each script**: they assume an empty in-memory state (the mesh script, for example,
expects exactly the 12 demo sensors).

```powershell
# terminal 1: cd SmartX.Api ; dotnet run      (restart it between scripts)
# terminal 2:
python tests/http/test_mesh_and_archive.py     # seeding, spanning tree, routes, failures, AVL range queries
python tests/http/test_stream_upgrades.py      # fault lifecycle, duplicate suppression, latency, undo/redo, archive history
python tests/http/test_suggestion_engine.py    # learning, executing, feedback, alert correlation, early warning
```

Every line prints `PASS` or `FAIL`, and the script ends with `FAILURES: 0` when everything is fine.
The stream scripts include real waits (a few seconds each) because they exercise timers and the background worker.
