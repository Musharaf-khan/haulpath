#!/usr/bin/env bash
# One-time Azure setup for the live demo. Run it yourself after `az login`.
# Creates: remote-state storage (with blob lease locking), an Entra app that GitHub
# Actions signs in as via OIDC (no stored secrets), and the GitHub repo variables.
#   ./scripts/bootstrap-azure.sh <github-owner>/<repo>
set -euo pipefail
REPO=${1:?usage: $0 <github-owner>/<repo>}
LOC=${LOC:-centralus}
SUB=$(az account show --query id -o tsv)
TENANT=$(az account show --query tenantId -o tsv)
STATE_RG=rg-haulpath-tfstate
STATE_SA=sthaulpath$RANDOM$RANDOM

echo "== remote state: $STATE_RG/$STATE_SA"
az group create -n "$STATE_RG" -l "$LOC" -o none
az storage account create -n "$STATE_SA" -g "$STATE_RG" -l "$LOC" --sku Standard_LRS \
  --min-tls-version TLS1_2 --allow-blob-public-access false --allow-shared-key-access false -o none
SA_ID=$(az storage account show -n "$STATE_SA" -g "$STATE_RG" --query id -o tsv)
ME=$(az ad signed-in-user show --query id -o tsv)
az role assignment create --assignee "$ME" --role "Storage Blob Data Contributor" --scope "$SA_ID" -o none
sleep 20   # RBAC propagation
az storage container create -n tfstate --account-name "$STATE_SA" --auth-mode login -o none

echo "== GitHub OIDC identity"
APP_ID=$(az ad app create --display-name "haulpath-github" --query appId -o tsv)
SP_ID=$(az ad sp create --id "$APP_ID" --query id -o tsv)
for subject in "repo:$REPO:ref:refs/heads/main" "repo:$REPO:pull_request" "repo:$REPO:environment:dev"; do
  az ad app federated-credential create --id "$APP_ID" --parameters "{
    \"name\": \"gh-$(echo "$subject" | tr -c 'a-zA-Z0-9' '-' | cut -c1-60)\",
    \"issuer\": \"https://token.actions.githubusercontent.com\",
    \"subject\": \"$subject\",
    \"audiences\": [\"api://AzureADTokenExchange\"]}" -o none
done
az role assignment create --assignee-object-id "$SP_ID" --assignee-principal-type ServicePrincipal \
  --role Contributor --scope "/subscriptions/$SUB" -o none
# Terraform creates role assignments (managed identities -> Service Bus / Key Vault).
az role assignment create --assignee-object-id "$SP_ID" --assignee-principal-type ServicePrincipal \
  --role "Role Based Access Control Administrator" --scope "/subscriptions/$SUB" -o none
az role assignment create --assignee-object-id "$SP_ID" --assignee-principal-type ServicePrincipal \
  --role "Storage Blob Data Contributor" --scope "$SA_ID" -o none

echo "== GitHub repo variables (not secrets: none of these are sensitive)"
gh variable set AZURE_CLIENT_ID -R "$REPO" -b "$APP_ID"
gh variable set AZURE_TENANT_ID -R "$REPO" -b "$TENANT"
gh variable set AZURE_SUBSCRIPTION_ID -R "$REPO" -b "$SUB"
gh variable set TF_STATE_RG -R "$REPO" -b "$STATE_RG"
gh variable set TF_STATE_ACCOUNT -R "$REPO" -b "$STATE_SA"
echo "Done. Next: Actions -> deploy -> Run workflow."
