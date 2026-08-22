#!/usr/bin/env bash
# Quality gate — must pass before any commit (CLAUDE.md).
#   dotnet format (verify) + build (warnings as errors) + tests + render/ingest smoke.
set -euo pipefail

cd "$(dirname "$0")/.."

echo "==> dotnet format (verify-no-changes)"
dotnet format --verify-no-changes

echo "==> dotnet build (warnings as errors)"
dotnet build -warnaserror --nologo

echo "==> dotnet test"
dotnet test --no-build --nologo

echo "==> render smoke test (Phase 0: dry-run no-op)"
dotnet run --project src/Pipeline --no-build -- render --dry-run

echo "==> ingest dry-run (Phase 0 deliverable)"
dotnet run --project src/Pipeline --no-build -- ingest --dry-run

echo "OK: check.sh green"
