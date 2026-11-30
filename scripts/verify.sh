#!/usr/bin/env bash
# Runs the same checks as the CI pipeline. Run it before you push.
set -euo pipefail
cd "$(dirname "$0")/.."

echo "== Backend: restore, build, test"
dotnet restore
dotnet build --no-restore -c Release
dotnet test --no-build -c Release

echo "== Frontend: install, test, build"
cd frontend
if [ -f package-lock.json ]; then npm ci; else npm install; fi
npm test
npm run build

echo "All checks passed."
