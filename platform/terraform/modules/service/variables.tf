variable "name" { type = string }
variable "platform" {
  description = "Outputs of the platform module"
  type = object({
    resource_group_name          = string
    location                     = string
    container_app_environment_id = string
    servicebus_namespace_id      = string
    key_vault_id                 = string
  })
}
variable "image" { type = string }
variable "ingress_port" {
  type        = number
  default     = null
  description = "Set to expose the app publicly; null for background workers"
}
variable "env" {
  type    = map(string)
  default = {}
}
variable "secret_env" {
  type        = map(string)
  default     = {}
  sensitive   = true
  description = "Env vars stored as Container Apps secrets. Plain secrets, not Key Vault references: Azure for Students gives 'express' environments, which reject keyVaultUrl secrets."
}
variable "extra_identity_ids" {
  type    = list(string)
  default = []
}
variable "servicebus_roles" {
  type        = list(string)
  default     = []
  description = "Grant only what the service needs, e.g. [\"Azure Service Bus Data Sender\"]"
}
variable "min_replicas" {
  type    = number
  default = 0 # scale to zero = free when idle
}
variable "max_replicas" {
  type    = number
  default = 3
}
