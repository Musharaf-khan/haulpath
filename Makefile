export DOCKER_HOST ?= unix://$(HOME)/.colima/default/docker.sock
export DOCKER_CONFIG ?= $(HOME)/.haulpath-docker
.PHONY: test up down e2e
test:
	dotnet test tests/Haulpath.Tests
up:
	docker compose up -d --build
down:
	docker compose down -v
e2e:
	dotnet test tests/Haulpath.E2E

.PHONY: kind-up kind-deploy kind-down
kind-up:
	kind create cluster --name haulpath --wait 120s
	kubectl apply -f deploy/kind/metrics-server.yaml
	docker network connect haulpath_default haulpath-control-plane || true
kind-deploy:
	docker compose build api worker
	kind load docker-image haulpath-api:latest haulpath-worker:latest --name haulpath
	helm upgrade --install haulpath-api charts/service -f deploy/kind/api.values.yaml --wait
	helm upgrade --install haulpath-worker charts/service -f deploy/kind/worker.values.yaml --wait
kind-down:
	kind delete cluster --name haulpath

.PHONY: chaos rollback
chaos:
	./scripts/chaos.sh
rollback:
	./scripts/rollback.sh $(or $(TARGET),local)
