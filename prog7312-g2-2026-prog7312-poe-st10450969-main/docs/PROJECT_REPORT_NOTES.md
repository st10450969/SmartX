# Notes for the PDF report (raw material, not the report)

The brief asks for a PDF containing an **Implementation Report**, a **Project Completion Report** (challenges and key
learnings from Task 3, linked to the actual work) and **Technology Recommendations**. The reflection has to be in your
own voice and describe what you actually experienced, so this file is the evidence and structure to write from. It
lists what happened, what it cost, what fixed it and where the proof is. Write the sentences yourself; the markers
are looking for your understanding.

## Suggested structure

1. **Introduction**: the brief (a Smart-X IoT mesh gateway), the three pillars, the stack and why (web-first: ASP.NET Core
   Minimal API plus React/Vite, Docker Compose).
2. **Implementation report** (data structures): for each structure say the problem, the structure, the complexity, a short
   code excerpt and a measured number. `README.md` section "Part 3 in depth" has all of it; do not paste it whole, summarise
   one structure per paragraph and point to the README for code.
3. **Project completion report**: what each part delivered, what you changed after each round of feedback
   (`UPDATES_FROM_FEEDBACK.md`), final test evidence (`TESTING_CHECKLIST.md`).
4. **Challenges and learnings** (below).
5. **Technology recommendations** (`TECHNOLOGY_RECOMMENDATIONS.md`, condensed).
6. **References** (Harvard, copied from the README and recommendations files).

## Challenges and what they taught (with evidence)

Pick the ones that mattered most to you; two or three well explained beat a long list.

| What went wrong | What it taught | Evidence |
|---|---|---|
| The first brief (a municipal-services app) turned out to be the wrong assignment, and the work was abandoned for Smart-X | Read the brief and rubric completely before designing anything | The repository was cleared and rebuilt; the commit history shows the restart |
| Spikes were being missed: the newest reading was counted in its own baseline, so with fewer than about 11 readings a spike could not reach 3 standard deviations | Statistics hide bugs; a test with a known answer finds them | Narration fix; the test that sends a spike after six readings |
| A fault could hide itself: critical readings fed the device's own baseline, so the next identical reading looked normal and the fault closed | Think about feedback loops between a detector and the data it learns from | `StreamPipeline` baseline rule; test: 5 repeated highs all stay critical |
| The suggestion engine missed alerts raised before it was first requested, because dependency injection created it lazily | Object lifetime is behaviour, not just plumbing | The engine is now built at startup; found by an API-only client test |
| A plain binary search tree degenerates into a list when keys arrive in time order | Know the worst case of the input, not just the average | AVL height 17 vs BST height 100,000 at 100,000 readings |
| Several requests could register the same MAC at once | Check-then-act needs one lock | 10 parallel registrations leave exactly one sensor and no orphan file |
| Some of my own tests were wrong (a regex that matched a heading, a count of 21 for a 22-byte file, a flood larger than the new-normal streak) | A failing test is a question, not an answer: decide whether the code or the test is wrong, and prove it | Each was investigated before changing anything |

## Learnings linked to Task 3

- **Trees:** balance is what turns "sorted by time" from a liability into an advantage. Measure visited nodes, not just elapsed time, because it does not depend on the machine.
- **Heaps:** the heap is the reason Prim and Dijkstra cost O(E log V); a custom comparer with a name tie-break makes the results reproducible.
- **Graphs:** BFS answers "how far, and who is reachable"; DFS with low-links answers "what breaks if this node dies"; a spanning tree minimises the whole network, not each node, so a node's tree route can cost more than its own cheapest path (sensor 0C: 20 versus 17).
- **Testing:** comparing every algorithm with a brute-force reference on 300 random graphs found nothing wrong in the algorithms, but it is what makes the claim credible.

## Numbers you can quote (all measured)

- AVL height for sorted inserts: 10 at 1,000, 14 at 10,000, 17 at 100,000; plain BST height equals n.
- 1% window: AVL visits 17, 108 and 1,012 nodes; a linear scan visits 1,000, 10,000 and 100,000.
- Demo network: 13 nodes, 20 links; spanning tree 25 of 64 total link cost (about 61% saved); one critical node (10:0B).
- Lane latency in test runs: critical about 0.3 to 0.6 ms average, standard about 115 to 155 ms average.
- Tests: 39 structure and algorithm checks, 95 live-API checks across three scripts, 39 component tests.

## Be ready to explain (viva questions)

1. Why does the AVL tree rebalance, and what does a rotation do?
2. Why is the range query O(log n + k) and not O(n)?
3. What does BFS give you that DFS does not, and the reverse?
4. Why is Prim's result a tree and not a path? What does it minimise?
5. What happens to routes when node 10:0B fails, and why does 10:0C become unreachable?
6. Why keep critical readings out of the baseline, and when does the system accept a new normal?
