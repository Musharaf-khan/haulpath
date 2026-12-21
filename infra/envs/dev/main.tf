terraform {
  required_version = ">= 1.6"
  required_providers {
    azurerm = { source = "hashicorp/azurerm", version = "~> 4.0" }
  }
}

# Auth comes from the environment: CI sets ARM_USE_OIDC=true (GitHub OIDC);
# on a laptop it falls back to your `az login` session.
provider "azurerm" {
  features {}
  storage_use_azuread = true
}

variable "image_tag" {
  type    = string
  default = "latest"
}
variable "image_repo" {
  type        = string
  description = "e.g. ghcr.io/<owner>"
}

module "platform" {
  source = "../../../platform/terraform/modules/platform"
  name   = "haulpath-dev"
  tags   = { project = "haulpath", env = "dev" }
}

locals {
  sb_env = {
    ServiceBus__FullyQualifiedNamespace = module.platform.servicebus_fqdn
  }
  appi = { APPLICATIONINSIGHTS_CONNECTION_STRING = module.platform.app_insights_connection_string }
}

module "api" {
  source           = "../../../platform/terraform/modules/service"
  name             = "haulpath-api"
  platform         = module.platform
  image            = "${var.image_repo}/haulpath-api:${var.image_tag}"
  ingress_port     = 8080
  env              = local.sb_env
  secret_env       = local.appi
  servicebus_roles = ["Azure Service Bus Data Sender"]
}

module "worker" {
  source             = "../../../platform/terraform/modules/service"
  name               = "haulpath-worker"
  platform           = module.platform
  image              = "${var.image_repo}/haulpath-worker:${var.image_tag}"
  min_replicas       = 1
  servicebus_roles   = ["Azure Service Bus Data Receiver"]
  extra_identity_ids = [module.platform.sql_admin_identity_id]
  env = merge(local.sb_env, {
    Sql__ConnectionString = "Server=${module.platform.sql_server_fqdn};Database=haulpath;Authentication=Active Directory Managed Identity;User Id=${module.platform.sql_admin_client_id};Encrypt=True"
  })
  secret_env = local.appi
}

output "api_url" { value = module.api.url }
