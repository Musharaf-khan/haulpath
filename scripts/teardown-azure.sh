#!/usr/bin/env bash
# Destroy everything the demo created so nothing keeps billing.
set -euo pipefail
cd "$(dirname "$0")/../infra/envs/dev"
terraform init -input=false -backend-config="resource_group_name=${TF_STATE_RG:?}" \
  -backend-config="storage_account_name=${TF_STATE_ACCOUNT:?}" -backend-config="container_name=tfstate"
terraform destroy -auto-approve -var "image_repo=${IMAGE_REPO:?e.g. ghcr.io/you}"
az group delete -n rg-haulpath-tfstate --yes --no-wait
echo "Destroyed app env; state resource group deletion started."
