#!/usr/bin/env bash
# One-time Azure setup for the live demo. Run it yourself after `az login`.
# Creates: remote-state storage (with blob lease locking), an managed identity that GitHub
# Actions signs in as via OIDC (no stored secrets), and the GitHub repo variables.
#   ./scripts/bootstrap-azure.sh <github-owner>/<repo>
set -euo pipefail
REPO=${1:?usage: $0 <github-owner>/<repo>}
LOC=${LOC:-northcentralus}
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

echo "== GitHub OIDC identity (user-assigned managed identity; works even when the"
echo "   directory blocks app registrations, as school tenants often do)"
az identity create -n id-haulpath-github -g "$STATE_RG" -l "$LOC" -o none
APP_ID=$(az identity show -n id-haulpath-github -g "$STATE_RG" --query clientId -o tsv)
SP_ID=$(az identity show -n id-haulpath-github -g "$STATE_RG" --query principalId -o tsv)
# GitHub may send either subject format: plain names, or names with immutable numeric IDs
# (repo:owner@<ownerId>/repo@<repoId>:...). Register both.
OWNER_ID=$(gh api "repos/$REPO" --jq .owner.id)
REPO_ID=$(gh api "repos/$REPO" --jq .id)
IDREPO="${REPO%%/*}@$OWNER_ID/${REPO##*/}@$REPO_ID"
i=0
for subject in "repo:$REPO:ref:refs/heads/main" "repo:$REPO:pull_request" "repo:$REPO:environment:dev" \
               "repo:$IDREPO:ref:refs/heads/main" "repo:$IDREPO:pull_request" "repo:$IDREPO:environment:dev"; do
  i=$((i+1))
  az identity federated-credential create -n "github-$i" --identity-name id-haulpath-github -g "$STATE_RG" \
    --issuer https://token.actions.githubusercontent.com --subject "$subject" \
    --audiences api://AzureADTokenExchange -o none
done
sleep 30   # let the new identity replicate before assigning roles
az role assignment create --assignee-object-id "$SP_ID" --assignee-principal-type ServicePrincipal \
  --role Contributor --scope "/subscriptions/$SUB" -o none
# Terraform creates role assignments (managed identities -> Service Bus / Key Vault).
# The condition limits this identity to granting ONLY these four data roles, so it
# cannot make itself (or anything else) Owner.
#   69a216fc... Service Bus Data Sender      4f6d3b9b... Service Bus Data Receiver
#   4633458b... Key Vault Secrets User       b86a8fe4... Key Vault Secrets Officer
ROLES="69a216fc-b8fb-44d8-bc22-1f3c2cd27a39, 4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0, 4633458b-17de-408a-b874-0445c86b69e6, b86a8fe4-44ce-4948-aee5-eccb2c155cd7"
COND="((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$ROLES})) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$ROLES}))"
az role assignment create --assignee-object-id "$SP_ID" --assignee-principal-type ServicePrincipal \
  --role "Role Based Access Control Administrator" --scope "/subscriptions/$SUB" \
  --condition "$COND" --condition-version "2.0" -o none
az role assignment create --assignee-object-id "$SP_ID" --assignee-principal-type ServicePrincipal \
  --role "Storage Blob Data Contributor" --scope "$SA_ID" -o none

echo "== GitHub repo variables (not secrets: none of these are sensitive)"
gh variable set AZURE_CLIENT_ID -R "$REPO" -b "$APP_ID"
gh variable set AZURE_TENANT_ID -R "$REPO" -b "$TENANT"
gh variable set AZURE_SUBSCRIPTION_ID -R "$REPO" -b "$SUB"
gh variable set TF_STATE_RG -R "$REPO" -b "$STATE_RG"
gh variable set TF_STATE_ACCOUNT -R "$REPO" -b "$STATE_SA"
echo "Done. Next: repo Settings -> Environments -> dev -> add yourself as a required reviewer,"
echo "then Actions -> deploy -> Run workflow."
