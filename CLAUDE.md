# CLAUDE.md — project invariants

Read PLAN.md first. This file is the short version Claude Code must obey in every
session. When PLAN.md and this file conflict, this file wins.

## Invariants (violating any of these is a bug, even if the user's prompt implies it)

- Every asserted fact about a person or outlet carries a source URL. Domain models
  reject dossier/history entries with an empty `Evidence` list. Never weaken this.
- No characterization labels anywhere in data, code, or copy: no bias/lean/ideology
  tags, no "oligarch"-type adjectives. Facts and cited records only.
- Public output shows at most headline + ≤200-char lede per article, always linked
  to the original. `full_text` is internal-only; never expose it in templates, JSON
  exports, or logs shipped off-machine.
- Ingestion only from `sources.yaml`. Never add a source in code. New sources require
  a sanctions/NEPLP-blocklist check recorded as `checked_date` in the YAML.
- Honor robots.txt and TDM opt-outs in every fetcher. Honest User-Agent. Back off on
  403/429 — never rotate agents or proxies to evade a block.
- No auto-publish. `publish` is a human-run command; LLM summaries render only with
  `status = approved`.
- Runtime LLM = Haiku-class via `ISummarizer` / `IMergeVerifier`; embeddings via
  `IEmbeddingProvider`. Never call flagship models from pipeline code. Serilog-log
  every LLM/embedding call (model, tokens, purpose).

## Engineering rules

- .NET 8, single console project `src/Pipeline` with subcommands (ingest, cluster,
  summarize, render, review, publish). No ASP.NET, no web framework — the site is
  static Scriban output in `dist/`.
- PostgreSQL 16 + pgvector via EF Core 8 (Npgsql provider + Pgvector.EntityFrameworkCore).
  No MongoDB. `QueryTrackingBehavior.NoTracking` is the context default. The article
  upsert (`ON CONFLICT`) and vector kNN queries are raw SQL via EF's
  `ExecuteSqlRaw`/`SqlQuery` — never emulate them in LINQ, never add bulk/upsert packages.
- Migrations ONLY via `dotnet ef migrations` CLI. Never hand-edit a migration's
  Designer file or the ModelSnapshot. If migrations desync, STOP and report — do not
  regenerate, squash, or "fix" migration state on your own.
- ALL data access lives under `src/Pipeline/Data/` (DbContext, entities, the raw-SQL
  hot paths). Pipeline modules call it through its public surface and never construct
  queries themselves. This keeps the data layer swappable in one evening.
- Prefer the BCL; justify every new NuGet package in the PR/commit message. Current
  approved set: Microsoft.EntityFrameworkCore (+ Design), Npgsql.EntityFrameworkCore.PostgreSQL,
  Pgvector.EntityFrameworkCore, Serilog, Polly, SmartReader, AngleSharp, Scriban,
  WTelegramClient, YamlDotNet, xUnit. Anything else: stop and ask.
- Nullable enabled, `-warnaserror`, `dotnet format` clean. Every module gets xUnit
  coverage; `bash scripts/check.sh` must pass before any commit.
- Secrets via environment / dotnet user-secrets, never in the repo. `.env.example`
  documents names only.
- User-facing strings in Latvian; code, comments, and commit messages in English.
- Conservative clustering: a missed merge is acceptable, a wrong merge is not.
- Do not refactor beyond the task asked. Do not add features not in PLAN.md phases.
  If a phase seems to need something extra, stop and say so instead of building it.

## Definition of done per phase

The deliverable line in PLAN.md for that phase runs on real data, checks pass, and
the human has spot-checked output. Then stop — do not start the next phase unprompted.
