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
