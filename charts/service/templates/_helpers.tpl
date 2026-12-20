{{- define "service.name" -}}{{ .Release.Name }}{{- end -}}
{{- define "service.labels" -}}
app.kubernetes.io/name: {{ include "service.name" . }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end -}}
