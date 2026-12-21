variable "name" {
  type        = string
  description = "Short environment prefix, e.g. haulpath-dev"
}
variable "location" {
  type        = string
  default     = "northcentralus"
  description = "Azure for Students allows only westus, westus2, northcentralus, germanywestcentral, denmarkeast"
}
variable "queues" {
  type    = list(string)
  default = ["load-posted"]
}
variable "max_delivery_count" {
  type    = number
  default = 5
}
variable "tags" {
  type    = map(string)
  default = {}
}
variable "alert_email" {
  type        = string
  default     = ""
  description = "Where alerts are emailed. Empty = alerts fire to the portal only."
}

variable "sql_location" {
  type        = string
  default     = "denmarkeast"
  description = "Azure for Students blocks new SQL servers in most allowed regions; denmarkeast accepts them. Apps stay in var.location (~100ms extra per DB call)."
}
