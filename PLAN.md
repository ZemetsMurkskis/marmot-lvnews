# PLAN.md — Latvian news coverage aggregator (working title: TBD)

## Concept

A static website that clusters Latvian news articles about the same event and shows,
side by side, how each outlet covered it: headline (verbatim, linked), timestamp, and
who did NOT cover it. Plus factual outlet profile pages (ownership, funding, history —
registry-sourced only). No bias ratings, no lean labels, no original reporting.
Inspiration: Ground News (blindspot mechanic only) and atmina.lv (evidence discipline;
architecture reference only — this is a clean-room build, no code reuse, license free
choice). Latvia-specific; LV + RU-language local outlets.

## Hard constraints (non-negotiable, enforce in code where possible)

1. **No claim without a source URL.** Dossier entries and any generated text that
   asserts a fact about a person or outlet must carry an evidence link. Enforce in the
   domain model: a history entry with an empty `Evidence` list fails validation and
   cannot render.
2. **No characterization tags.** No "oligarchy", "pro-RU", "conservative", "liberal"
   etc. Only registry facts (owner, funding, language, region, legal form) and cited
   documented events (court judgments, KNAB/NEPLP decisions, official inquiries).
3. **Snippet cap.** Public pages show at most: outlet name, verbatim headline,
   timestamp, link, and a lede snippet ≤ 200 characters. Renderer enforces the cap.
   Full article text is stored internally for clustering only and never rendered.
4. **Sanctioned-source guard.** `sources.yaml` is a curated allowlist. Ingestion
   refuses any source not on it. Before adding a source, check it against the EU
   sanctions list and NEPLP's blocked-resource list; record `checked_date` per source.
   Sanctioned/blocked outlets are never quoted or embedded.
5. **Robots/TDM respect.** Fetcher honors robots.txt and TDM opt-out signals.
   Back off on 403/429; honest User-Agent; never rotate agents/proxies to evade blocks.
6. **Human publish gate.** Nothing deploys automatically. Pipeline output lands in a
   review queue; a human approves via CLI before the static site is rebuilt/pushed.
   LLM-written summaries are always reviewed before publish.
7. **Accountability pages.** Site ships with a methodology page and a corrections /
   right-of-reply contact.

## Non-goals for v1

X/Twitter ingestion; sentiment analysis; person-level ratings; bias scores of any
kind; comments/accounts; full-text republication; mobile app; monetization.

## Stack (fixed — do not substitute without discussion)

- **.NET 8** console app (`Pipeline`) with subcommands: `ingest`, `cluster`,
  `summarize`, `render`, `review`, `publish`. No ASP.NET — output is static files.
- **PostgreSQL 16 + pgvector** in Docker (existing home box / cheap VPS). Data access
  via **EF Core 8** (Npgsql provider + Pgvector.EntityFrameworkCore), migrations via
  `dotnet ef` CLI only. Guardrails: `QueryTrackingBehavior.NoTracking` as the context
  default; the two hot paths (article upsert `ON CONFLICT`, vector kNN) are raw SQL
  through EF's `ExecuteSqlRaw`/`SqlQuery` — no third-party bulk/upsert packages.
- **Serilog** (console + file sinks; same conventions as the day job).
- HTTP: `HttpClient` + **Polly** (retry/backoff). RSS: `System.ServiceModel.Syndication`
  with a raw-XML fallback for malformed feeds. Extraction: **SmartReader** first,
  per-site AngleSharp CSS selectors in config for outlets it handles badly.
  (Escape hatch, only if extraction quality actually hurts clustering: a ~10-line
  trafilatura HTTP sidecar container. Do not build it preemptively.)
- Telegram: **WTelegramClient** (public channels, read-only, personal api_id).
- Embeddings: **API-based via `IEmbeddingProvider`** (single method, provider switch).
  Default: OpenAI `text-embedding-3-small` (multilingual, ~cents/month at our volume).
  Vectors stored in pgvector.
- LLM: **`ISummarizer` / `IMergeVerifier` adapters**, Haiku 4.5 default; OpenAI
  mini-class as the A/B alternative for Latvian fluency. Flagships never called at
  runtime. Log every call (model, tokens, purpose) via Serilog.
- Templates: **Scriban** → static HTML into `dist/`; deploy = git push to a
  Cloudflare Pages / GitHub Pages repo, triggered only by `publish` after review.
- Scheduling: systemd timer or cron on the box running Postgres, every 2–3 h.
- Quality gates: xUnit tests per module; `scripts/check.sh` = `dotnet format
  --verify-no-changes` + `dotnet build -warnaserror` + `dotnet test` + render
  smoke test. Must pass before any commit.

## Phase 0 — Skeleton (1 evening)

- Solution layout: `src/Pipeline/` (single project, folders per module: Ingest,
  Cluster, Summarize, Dossiers, Render, Review), `templates/`,
  `sources.yaml`, `tests/Pipeline.Tests/`, `scripts/check.sh`, `docker-compose.yml`
  (Postgres + pgvector), `.env.example` (names only; secrets in user-secrets/env).
- Initial EF migration (via `dotnet ef migrations add Initial`): `sources`, `articles`
  (id, source_id, url UNIQUE, title, lede, full_text, lang, published_at, fetched_at),
  `clusters`, `cluster_members`, `summaries` (status draft/approved/rejected),
  `article_embeddings vector(1536)` via Pgvector.EntityFrameworkCore.
- Read atmina-lv's ARCHITECTURE.md and sources.yaml for reference (concepts only —
  clean-room, no code copying).
- Deliverable: `dotnet run -- ingest --dry-run` executes end to end as a no-op;
  check.sh green.

## Phase 1 — Ingestion (2–3 evenings)

- RSS poller for ~10 outlets (LSM, Delfi, TVNET, NRA, Diena, LA, Jauns.lv, Apollo,
  rus.Delfi, press.lv — verify each feed URL exists first). Dedupe on canonical URL.
- SmartReader full-text for internal use; language detection stored per article.
- WTelegramClient ingester for ~8–10 public Telegram channels (allowlist-checked),
  mapped into `articles` with `source_type = telegram`.
- Deliverable: DB accumulating a normal day's Latvian news (~300–600 items) on cron.

## Phase 2 — Clustering (2–3 evenings, the heart)

- Embed `title + lede` via `IEmbeddingProvider`; store in pgvector.
- Greedy agglomerative clustering: cosine threshold + 48 h sliding window, implemented
  with pgvector nearest-neighbor queries.
- `IMergeVerifier` (Haiku) ONLY for borderline pairs in the gray similarity band:
  "same real-world event? yes/no". Log every decision.
- Deliverable: one week of real data clustered; manual spot-check ≥ 20 clusters.
  Tune conservative: a missed merge is acceptable, a wrong merge is not.

## Phase 3 — Site (3–4 evenings)

- Scriban templates: home (today's clusters, largest first) · cluster page (coverage
  matrix: outlet × headline × time; "not covered by: …" row) · blindspots page (most
  lopsided coverage this week) · outlet index · methodology · corrections/contact.
- Latvian UI strings. `render` builds `dist/`; `publish` pushes to Pages repo.
- Deliverable: live site with real clusters, no summaries yet.

## Phase 4 — Summaries + review queue (2 evenings)

- `ISummarizer` A/B: Haiku vs. OpenAI mini on 20 real clusters for Latvian fluency;
  pick winner; record the decision and date in CLAUDE.md.
- `review` command: list drafts → approve / edit / reject; only approved render.
- Deliverable: daily flow = cron ingest+cluster → 10–15 min human review → publish.

## Phase 5 — Outlet dossiers (research-heavy, parallelizable)

- `sources/<outlet>.yaml`, validated against the domain model. Fixed template order
  for every outlet: founding → ownership timeline (valid_from/valid_to) → funding
  (MAF grants, state payments, parent group) → editorial leadership → documented
  events (each with evidence[]) → right-of-reply note.
- Research inputs: Uzņēmumu reģistrs (incl. UBO), NEPLP register, Mediju atbalsta
  fonds grant lists, court records, official inquiry documents. Claude drafts;
  a human verifies EVERY evidence link before commit (a hallucinated ownership chain
  is the project's worst possible bug).
- Deliverable: 12–15 dossiers rendered as profile pages, linked from coverage matrix.

## Phase 6 — Later / optional

Per-outlet coverage statistics (party-mention counts, topic distribution — data, not
verdicts) · more RU-language LV outlets · X via unofficial scraper (accept breakage) ·
JSON export / open-data layer · Bluesky/Mastodon sources.

## Ops & budget

- Dev: Claude Code on Pro (Fable 5 or Opus 4.8 for planning; cheaper model for grunt
  edits). Keep tasks phase-sized; this file + CLAUDE.md are the spec.
- Runtime: Haiku 4.5 on the $100 API credit; embeddings ~cents/month on a separate
  OpenAI key. Rough math: ~500 items/day, only borderline pairs + ~30 summaries hit
  the LLM ≈ well under $0.20/day → the credit covers a year. If it doesn't, something
  is misconfigured — investigate, don't top up.
- Time cost after launch: 10–15 min/day review. If that stops being sustainable,
  reduce cron frequency rather than removing the human gate.
