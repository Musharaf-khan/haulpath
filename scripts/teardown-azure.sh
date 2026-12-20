#!/usr/bin/env bash
# Destroy everything the demo created so nothing keeps billing.
set -euo pipefail
cd "$(dirname "$0")/../infra/envs/dev"
terraform init -input=false -backend-config="resource_group_name=${TF_STATE_RG:?}" \
  -backend-config="storage_account_name=${TF_STATE_ACCOUNT:?}" -backend-config="container_name=tfstate"
terraform destroy -auto-approve -var "image_repo=${IMAGE_REPO:?e.g. ghcr.io/you}"
az group delete -n rg-haulpath-tfstate --yes --no-wait
# Remove the GitHub deploy identity too, so the repo is no longer trusted by your subscription.
APP_ID=$(az ad app list --display-name "haulpath-github" --query "[0].appId" -o tsv)
if [ -n "$APP_ID" ]; then
  SP_ID=$(az ad sp show --id "$APP_ID" --query id -o tsv 2>/dev/null || true)
  [ -n "$SP_ID" ] && az role assignment delete --assignee "$SP_ID" --yes 2>/dev/null || true
  az ad app delete --id "$APP_ID"
fi
echo "Destroyed app env, deploy identity and its role assignments; state resource group deletion started."
