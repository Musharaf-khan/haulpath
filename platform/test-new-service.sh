#!/usr/bin/env bash
# Scaffolds a throwaway service into a temp copy of the repo and validates every generated piece.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT
git -C "$ROOT" ls-files -z | (cd "$ROOT" && xargs -0 tar cf -) | tar xf - -C "$TMP"
cp "$ROOT/platform/new-service" "$TMP/platform/new-service" 2>/dev/null || true
cp -R "$ROOT/platform/templates" "$TMP/platform/" 2>/dev/null || true
cd "$TMP"

./platform/new-service demo-svc

test -f services/demo-svc/Dockerfile
test -f services/demo-svc/src/Program.cs
test -f infra/envs/dev/demo-svc.tf
test -f .github/workflows/demo-svc.yml
test -f deploy/kind/demo-svc.values.yaml
! grep -rq "__NAME__" services/demo-svc infra/envs/dev/demo-svc.tf .github/workflows/demo-svc.yml deploy/kind/demo-svc.values.yaml

dotnet build services/demo-svc/src -nologo -v q > /dev/null
(cd infra/envs/dev && terraform init -backend=false -input=false > /dev/null && terraform validate -no-color)
actionlint .github/workflows/demo-svc.yml
helm template demo-svc charts/service -f deploy/kind/demo-svc.values.yaml > /dev/null

# rejects bad names
if ./platform/new-service "Bad_Name" 2>/dev/null; then echo "accepted invalid name"; exit 1; fi
if ./platform/new-service demo-svc 2>/dev/null; then echo "overwrote existing service"; exit 1; fi
echo "PASS: new-service scaffold is valid"
