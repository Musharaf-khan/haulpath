#!/usr/bin/env bash
# Roll back a bad deploy.
#   local : helm rollback to the previous release revision on kind
#   azure : reactivate the previous Container Apps revision (Single-revision mode on student/express environments;
#           on a standard environment, switch the module back to Multiple and use traffic weights)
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
    echo "activating $prev (current: $cur); Single mode keeps only the active revision, so this deactivates $cur"
echo "note: the next terraform apply deploys the image tag in Terraform again; fix forward or revert the commit"
az containerapp revision activate -n "$APP" -g "$RG" --revision "$prev" -o none
    ;;
  *) echo "usage: $0 [local|azure]"; exit 2 ;;
esac
echo "rolled back $APP ($TARGET)"
