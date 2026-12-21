#!/usr/bin/env bash
# Destroy everything the demo created so nothing keeps billing.
set -euo pipefail
cd "$(dirname "$0")/../infra/envs/dev"
terraform init -input=false -backend-config="resource_group_name=${TF_STATE_RG:?}" \
  -backend-config="storage_account_name=${TF_STATE_ACCOUNT:?}" -backend-config="container_name=tfstate"
terraform destroy -auto-approve -var "image_repo=${IMAGE_REPO:?e.g. ghcr.io/you}"
# Remove the GitHub deploy identity's role assignments, then the state RG (which holds the identity).
SP_ID=$(az identity show -n id-haulpath-github -g rg-haulpath-tfstate --query principalId -o tsv 2>/dev/null || true)
[ -n "$SP_ID" ] && az role assignment delete --assignee "$SP_ID" --yes 2>/dev/null || true
az group delete -n rg-haulpath-tfstate --yes --no-wait
echo "Destroyed app env and deploy identity; state resource group deletion started."
