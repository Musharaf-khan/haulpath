#!/usr/bin/env bash
# Roll back a bad deploy.
#   local : helm rollback to the previous release revision on kind
#   azure : shift 100% traffic to the previous Container Apps revision (instant, no rebuild)
set -euo pipefail
TARGET=${1:-local}
APP=${APP:-haulpath-api}

case "$TARGET" in
  local)
    helm history "$APP" --max 5
    helm rollback "$APP" 0 --wait --timeout 120s   # 0 = previous revision
    kubectl rollout status "deploy/$APP" --timeout=120s
    ;;
  azure)
    RG=${RG:-rg-haulpath-dev}
    # bash 3.2 (macOS) compatible: no mapfile, no negative indexes
    revs=$(az containerapp revision list -n "$APP" -g "$RG" \
      --query "sort_by([?properties.active], &properties.createdTime)[].name" -o tsv)
    count=$(printf '%s\n' "$revs" | grep -c .)
    [ "$count" -ge 2 ] || { echo "need at least 2 active revisions"; exit 1; }
    prev=$(printf '%s\n' "$revs" | tail -n 2 | head -n 1)
    cur=$(printf '%s\n' "$revs" | tail -n 1)
    echo "routing 100% traffic to $prev (current: $cur)"
    echo "note: the next terraform apply routes traffic back to the latest revision; fix forward or revert the commit"
    az containerapp ingress traffic set -n "$APP" -g "$RG" --revision-weight "$prev=100" -o none
    ;;
  *) echo "usage: $0 [local|azure]"; exit 2 ;;
esac
echo "rolled back $APP ($TARGET)"
