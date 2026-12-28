# M4 performance check (2026-12-28, code at `a45269f`)

Measured by the coordinator on a laptop (4 cores, 7.6 GB RAM) that was running other builds: load average about 5. The demo stack ran from an exported copy of HEAD with `docker compose up -d --build --wait`. Each API and page figure is the median and the worst of 7 requests, one at a time.

| What | Target | Result |
|---|---|---|
| Upload of 5,000 results, 5.1 MiB, demo stack | under 5 s on a GitHub-hosted runner (NFR-004, measured, not gated) | 3.8 to 6.9 s over nine uploads; the first ones after a start are the slow ones |
| `Upload_5000Results_CompletesUnder5s` | gate at 15 s | passes, 6.4 s in a cold test process |
| Demo from nothing: build, start, seed | under 2 min (NFR-005) | 18 to 19 s with the base images already pulled; the download is not in this |
| Findings list, 50 per page | none | 49 ms, worst 156 ms (page 100: 77 ms, worst 89 ms) |
| Text search | none | 72 ms, worst 206 ms |
| Trend | none | 7 ms, worst 32 ms |
| Run comparison, current statistics | none | 179 ms, worst 250 ms |
| Run comparison right after several large uploads | none | 1,145 ms, worst 1,580 ms |
| Pages: start, project, comparison | none | 27, 76 and 174 ms |
| Memory after the uploads | none | app 385 MiB, database 94 MiB |

## Findings
1. **Minor, not fixed: the run comparison is slow until PostgreSQL refreshes its statistics.** After several 5,000-result uploads in a few seconds the comparison took about 1.1 s; after a manual `ANALYZE` the same request took 0.18 s. Autovacuum does this by itself, by default within about a minute. No target covers it. If it matters later, run `ANALYZE occurrences, findings` after a large ingest, or rewrite the comparison as one grouped query.
2. **NFR-004 is not confirmed.** The target names a GitHub-hosted runner. On this loaded laptop some uploads miss 5 s. Read the figure from the CI run after the next push.

Not measured: many users at once, a database with far more than 12,500 findings, a first start with nothing downloaded.
