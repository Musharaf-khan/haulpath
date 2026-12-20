resource "azurerm_monitor_action_group" "oncall" {
  name                = "ag-${var.name}"
  resource_group_name = azurerm_resource_group.this.name
  short_name          = "oncall"

  dynamic "email_receiver" {
    for_each = var.alert_email == "" ? [] : [var.alert_email]
    content {
      name          = "oncall-email"
      email_address = email_receiver.value
    }
  }
}

# Error rate > 5% over 5 minutes (ignores tiny samples so one failed request at 3am doesn't page).
resource "azurerm_monitor_scheduled_query_rules_alert_v2" "error_rate" {
  name                 = "alert-${var.name}-error-rate"
  location             = var.location
  resource_group_name  = azurerm_resource_group.this.name
  scopes               = [azurerm_application_insights.this.id]
  severity             = 1
  evaluation_frequency = "PT5M"
  window_duration      = "PT5M"
  description          = "API 5xx error rate above 5%. Runbook: docs/runbook-dlq.md"

  criteria {
    query                   = <<-KQL
      requests
      | summarize total = count(), failed = countif(toint(resultCode) >= 500)
      | where total >= 20
      | extend error_rate = todouble(failed) / total
    KQL
    time_aggregation_method = "Maximum"
    metric_measure_column   = "error_rate"
    operator                = "GreaterThan"
    threshold               = 0.05
    failing_periods {
      minimum_failing_periods_to_trigger_alert = 1
      number_of_evaluation_periods             = 1
    }
  }

  action {
    action_groups = [azurerm_monitor_action_group.oncall.id]
  }
}

# p95 latency > 1s over 5 minutes.
resource "azurerm_monitor_scheduled_query_rules_alert_v2" "p95_latency" {
  name                 = "alert-${var.name}-p95-latency"
  location             = var.location
  resource_group_name  = azurerm_resource_group.this.name
  scopes               = [azurerm_application_insights.this.id]
  severity             = 2
  evaluation_frequency = "PT5M"
  window_duration      = "PT5M"
  description          = "API p95 latency above 1s. Runbook: docs/runbook-dlq.md"

  criteria {
    query                   = <<-KQL
      requests
      | summarize p95_ms = percentile(duration, 95), total = count()
      | where total >= 20
    KQL
    time_aggregation_method = "Maximum"
    metric_measure_column   = "p95_ms"
    operator                = "GreaterThan"
    threshold               = 1000
    failing_periods {
      minimum_failing_periods_to_trigger_alert = 1
      number_of_evaluation_periods             = 1
    }
  }

  action {
    action_groups = [azurerm_monitor_action_group.oncall.id]
  }
}
