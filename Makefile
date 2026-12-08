# Brug fra værten:  make <target>
#
# På værten kalder Makefile selv docker compose og kører targetet i dev-containeren
# (som har .NET SDK, EF CLI og MySQL-klient). Inde i containeren (RP_DEV_CONTAINER=1,
# sat i compose.yaml) køres kommandoerne direkte. Databaserne nås via Compose-servicenavne.

.DEFAULT_GOAL := help

ifeq ($(RP_DEV_CONTAINER),1)
# ---------------------------------------------------------------------------
# Inde i dev-containeren
# ---------------------------------------------------------------------------

SHELL := /bin/bash
.SHELLFLAGS := -eu -o pipefail -c

SOLUTION := RottenPotatoes.sln
API      := src/RottenPotatoes.Api
DATA     := src/RottenPotatoes.Data
MIGRATOR := src/RottenPotatoes.Migrator
USERS_SQL  := database/mysql/security/01_users_and_privileges.sql
BACKUP_SQL := database/mysql/security/02_backup_user.sql
FULL_DUMP  := database/mysql/init/rotten_potatoes_full_dump.sql

# Erstatter {{...}}-pladsholderne i brugerscripts med passwords fra miljøet. ${VAR-}: i skyen findes
# RP_BACKUP_PASSWORD ikke (dens script køres kun lokalt); de krævede tjekkes med require-passwords.
USER_PASSWORDS = -e "s|{{RP_API_PASSWORD}}|$${RP_API_PASSWORD-}|g" \
	-e "s|{{RP_MIGRATOR_PASSWORD}}|$${RP_MIGRATOR_PASSWORD-}|g" \
	-e "s|{{RP_BACKUP_PASSWORD}}|$${RP_BACKUP_PASSWORD-}|g" \
	-e "s|{{RP_READER_PASSWORD}}|$${RP_READER_PASSWORD-}|g" \
	-e "s|{{RP_CATALOG_READER_PASSWORD}}|$${RP_CATALOG_READER_PASSWORD-}|g"

# $(call require-passwords,VARIABLER,FIL): stopper, hvis en variabel mangler eller har andre tegn
# end bogstaver, tal og _ (passwords indsættes direkte i SQL og connection strings).
require-passwords = for variable in $(1); do \
	printenv "$$variable" | grep -Eqx '[A-Za-z0-9_]+' \
		|| { echo "Sæt $$variable i $(2) med kun bogstaver, tal og _."; exit 2; }; \
	done

# Azure Database for MySQL: admin-forbindelse med TLS (værdier fra .env.cloud).
AZURE_MYSQL = MYSQL_PWD="$$AZURE_MYSQL_ADMIN_PASSWORD" mysql -h "$$AZURE_MYSQL_HOST" -u "$$AZURE_MYSQL_ADMIN_USER" \
	--ssl-mode=REQUIRED --default-character-set=utf8mb4
# Azure-admin har ikke SUPER: DEFINER fjernes (objekterne ejes så af admin), og SQL_LOG_BIN kan ikke slås fra.
FOR_AZURE := sed -E -e 's/DEFINER=`[^`]+`@`[^`]+`//g' -e '/SQL_LOG_BIN/d'

MYSQL_HOST ?= mysql
MYSQL_DB   := rotten_potatoes
MONGO_HOST ?= mongo
NEO4J_HOST ?= neo4j

# Antal tabeller i rotten_potatoes (tom streng hvis MySQL ikke kan nås)
# Tidsgrænser, så kommandoer melder fejl i stedet for at hænge, hvis MySQL ikke svarer.
COUNT_TABLES = MYSQL_PWD="$$MYSQL_ROOT_PASSWORD" timeout 20 mysql --connect-timeout=5 -h $(MYSQL_HOST) -u root -N -B \
	-e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$(MYSQL_DB)' AND table_type='BASE TABLE'"

.PHONY: help up down restore build clean db-status db-import db-apply db-users mysql-users db-backup scaffold api migrator mongo-users mongo-reset mongo-dump mongo-load neo4j-dump neo4j-load cloud-mysql cloud-migrate integration-test

help: ## Viser tilgængelige kommandoer
	@echo "Brug: make <target>"
	@echo
	@grep -E '^[a-z-]+:.*## ' $(MAKEFILE_LIST) | awk 'BEGIN {FS = ":.*## "} {printf "  %-10s %s\n", $$1, $$2}'

integration-test: ## Kører samme Postman-integrationstest mod MySQL, MongoDB og Neo4j
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

up: ## Starter MySQL, MongoDB og Neo4j og venter til de er klar
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

down: ## Stopper og fjerner containerne (data i volumes bevares)
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

db-users: ## Opretter/opdaterer MySQL- og MongoDB-brugere (passwords fra .env)
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

mongo-users: ## Opretter/opdaterer MongoDB-brugere og roller (passwords fra .env)
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

mongo-reset: ## Sletter MongoDB-databasen før en ny migrering: make mongo-reset CONFIRM=yes
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

mongo-dump: ## Dumper MongoDB-databasen til database/mongodb/dump/
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

mongo-load: ## Erstatter MongoDB-databasen med dumpet: make mongo-load CONFIRM=yes
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

neo4j-dump: ## Dumper Neo4j-databasen til database/neo4j/dump/ (Neo4j stoppes kortvarigt)
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

neo4j-load: ## Erstatter Neo4j-databasen med dumpet: make neo4j-load CONFIRM=yes
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

restore: ## Restore NuGet dependencies
	dotnet restore $(SOLUTION)

build: ## Bygger solution
	dotnet build $(SOLUTION)

clean: ## Rydder buildfiler (.container-build/ samt bin/ og obj/)
	rm -rf .container-build
	find src -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +

db-status: ## Kontrollerer forbindelsen til MySQL, MongoDB og Neo4j
	@ok=1; mysql_up=1; \
	if tables=$$($(COUNT_TABLES) 2>/dev/null); then \
		echo "MySQL:   OK  ($(MYSQL_DB): $$tables tabeller)"; \
	else echo "MySQL:   FEJL (svarer ikke på $(MYSQL_HOST):3306; kører den, eller importerer den stadig dumpet? Se: docker compose ps)"; ok=0; mysql_up=0; fi; \
	if [ $$mysql_up -eq 1 ]; then \
		for login in "$$MYSQL_USER:$$MYSQL_PASSWORD" "rp_api:$$RP_API_PASSWORD" "rp_migrator:$$RP_MIGRATOR_PASSWORD" "rp_backup:$$RP_BACKUP_PASSWORD" \
			"rp_reader:$$RP_READER_PASSWORD" "rp_catalog_reader:$$RP_CATALOG_READER_PASSWORD"; do \
			user=$${login%%:*}; password=$${login#*:}; \
			if MYSQL_PWD="$$password" timeout 20 mysql --connect-timeout=5 -h $(MYSQL_HOST) -u "$$user" -N -B -e "SELECT 1" $(MYSQL_DB) >/dev/null 2>&1; then \
				echo "MySQL:   OK  (bruger $$user)"; \
			else echo "MySQL:   FEJL (bruger $$user kan ikke logge ind; mangler den, så kør: make db-users)"; ok=0; fi; \
		done; \
	fi; \
	if timeout 3 bash -c 'exec 3<>/dev/tcp/$(MONGO_HOST)/27017' 2>/dev/null; then \
		echo "MongoDB: OK  ($(MONGO_HOST):27017 svarer, login testes af migratoren)"; \
	else echo "MongoDB: FEJL ($(MONGO_HOST):27017 svarer ikke)"; ok=0; fi; \
	if curl -fsS -m 5 -u "neo4j:$$NEO4J_PASSWORD" -H 'Content-Type: application/json' \
		-d '{"statements":[{"statement":"RETURN 1"}]}' http://$(NEO4J_HOST):7474/db/neo4j/tx/commit \
		| grep -q '"errors":\[\]'; then \
		echo "Neo4j:   OK  (login + RETURN 1 på databasen neo4j)"; \
	else echo "Neo4j:   FEJL (kan ikke logge ind på $(NEO4J_HOST):7474)"; ok=0; fi; \
	if [ $$ok -eq 0 ]; then echo; echo "Start databaserne: make up"; exit 1; fi

db-import: ## Importerer MySQL-dump: make db-import DUMP=database/mysql/init/<fil>.sql [CONFIRM=yes]
	@if [ -z "$(DUMP)" ]; then \
		echo "Angiv dump-filen, fx: make db-import DUMP=database/mysql/init/rotten_potatoes_full_dump.sql"; exit 2; fi
	@if [ ! -f "$(DUMP)" ]; then echo "Filen findes ikke: $(DUMP)"; exit 2; fi
	@if ! tables=$$($(COUNT_TABLES) 2>/dev/null); then \
		echo "Kan ikke forbinde til MySQL. Start databaserne: make up"; exit 2; fi; \
	if [ "$$tables" -gt 0 ] && [ "$(CONFIRM)" != "yes" ]; then \
		echo "$(MYSQL_DB) indeholder allerede $$tables tabeller."; \
		echo "Dumpet kan droppe og genskabe tabeller (DROP TABLE IF EXISTS), så eksisterende data kan gå tabt."; \
		echo "Tag evt. backup først (se README). Bekræft eksplicit med:"; \
		echo "  make db-import DUMP=$(DUMP) CONFIRM=yes"; \
		exit 3; \
	fi; \
	echo "Importerer $(DUMP) i $(MYSQL_DB) som root ..."; \
	MYSQL_PWD="$$MYSQL_ROOT_PASSWORD" mysql -h $(MYSQL_HOST) -u root --default-character-set=utf8mb4 $(MYSQL_DB) < "$(DUMP)"; \
	echo "Import færdig: $$($(COUNT_TABLES)) tabeller i $(MYSQL_DB)."

db-apply: ## Kører et SQL-ændringsscript som root: make db-apply FILE=database/mysql/changes/<fil>.sql
	@if [ -z "$(FILE)" ]; then \
		echo "Angiv scriptet, fx: make db-apply FILE=database/mysql/changes/01_user_activity_triggers.sql"; exit 2; fi
	@if [ ! -f "$(FILE)" ]; then echo "Filen findes ikke: $(FILE)"; exit 2; fi
	@if grep -q '{{' "$(FILE)"; then \
		echo "$(FILE) indeholder {{...}}-pladsholdere. Brugere og rettigheder oprettes med: make mysql-users"; exit 2; fi
	@echo "Kører $(FILE) som root ..."
	@MYSQL_PWD="$$MYSQL_ROOT_PASSWORD" mysql -h $(MYSQL_HOST) -u root --default-character-set=utf8mb4 $(MYSQL_DB) < "$(FILE)"
	@echo "Færdig."

mysql-users: ## Opretter/opdaterer kun MySQL-brugere (passwords fra .env)
	@$(call require-passwords,RP_API_PASSWORD RP_MIGRATOR_PASSWORD RP_BACKUP_PASSWORD RP_READER_PASSWORD RP_CATALOG_READER_PASSWORD,.env (se .env.example))
	@echo "Opretter/opdaterer brugere fra $(USERS_SQL) og $(BACKUP_SQL) som root ..."
	@sed $(USER_PASSWORDS) "$(USERS_SQL)" "$(BACKUP_SQL)" | MYSQL_PWD="$$MYSQL_ROOT_PASSWORD" mysql -h $(MYSQL_HOST) -u root
	@echo "Færdig. Kontrollér med: make db-status"

cloud-mysql: ## Indlæser MySQL-dump, ændringer og brugere i Azure Database for MySQL: make cloud-mysql CONFIRM=yes
	@for variable in AZURE_MYSQL_HOST AZURE_MYSQL_ADMIN_USER AZURE_MYSQL_ADMIN_PASSWORD; do \
		[ -n "$$(printenv "$$variable")" ] || { echo "Sæt $$variable i .env.cloud (se .env.cloud.example)."; exit 2; }; \
	done
	@$(call require-passwords,RP_API_PASSWORD RP_MIGRATOR_PASSWORD RP_READER_PASSWORD RP_CATALOG_READER_PASSWORD,.env.cloud)
	@echo "Indlæser $(FULL_DUMP) i $$AZURE_MYSQL_HOST ..."
	@$(FOR_AZURE) "$(FULL_DUMP)" | $(AZURE_MYSQL)
	@for script in database/mysql/changes/*.sql; do echo "  $$script"; $(FOR_AZURE) "$$script" | $(AZURE_MYSQL); done
	@echo "Opretter/opdaterer brugere fra $(USERS_SQL) ..."
	@sed $(USER_PASSWORDS) "$(USERS_SQL)" | $(AZURE_MYSQL)
	@echo "Færdig."

cloud-migrate: ## Migrerer til MongoDB Atlas og AuraDB (.env.cloud): make cloud-migrate [TARGET=mongo|neo4j]
	@echo "'make $@' skal køres på værten, ikke inde i dev-containeren."; exit 2

db-backup: ## Fuld backup af rotten_potatoes til backups/ (som rp_backup). Gendan: make db-import DUMP=<fil> CONFIRM=yes
	@mkdir -p backups
	@file="backups/$(MYSQL_DB)_$$(date +%Y-%m-%d_%H%M%S).sql"; \
	echo "Backup af $(MYSQL_DB) til $$file som rp_backup ..."; \
	MYSQL_PWD="$$RP_BACKUP_PASSWORD" mysqldump -h $(MYSQL_HOST) -u rp_backup \
		--single-transaction --routines --triggers --events --no-tablespaces --set-gtid-purged=OFF \
		--default-character-set=utf8mb4 --databases $(MYSQL_DB) > "$$file" \
		|| { rm -f "$$file"; echo "Backup fejlede (findes rp_backup? kør: make mysql-users)"; exit 1; }; \
	echo "Færdig: $$file ($$(du -h "$$file" | cut -f1))"

scaffold: ## Genererer EF Core entities og DbContext fra MySQL (Database First)
	@if ! tables=$$($(COUNT_TABLES) 2>/dev/null); then \
		echo "Kan ikke forbinde til MySQL. Start databaserne: make up"; exit 2; fi; \
	if [ "$$tables" -eq 0 ]; then \
		echo "Databasen $(MYSQL_DB) har ingen tabeller endnu. Importér dumpet først:"; \
		echo "  make db-import DUMP=database/mysql/init/rotten_potatoes_full_dump.sql"; \
		exit 2; \
	fi
	@# Data er både mål- og startup-projekt; connection string tages fra miljøvariablen
	@# (compose.yaml/.env) og skrives ikke ud her. --no-onconfiguring: den kommer heller
	@# ikke ind i den genererede kode. --msbuildprojectextensionspath: se Directory.Build.props.
	@echo "dotnet ef dbcontext scaffold \$$SCAFFOLD_CONNECTION_STRING Pomelo.EntityFrameworkCore.MySql --project $(DATA) ..."
	@dotnet ef dbcontext scaffold "$$SCAFFOLD_CONNECTION_STRING" Pomelo.EntityFrameworkCore.MySql \
		--project $(DATA) \
		--msbuildprojectextensionspath .container-build/obj/RottenPotatoes.Data \
		--context RottenPotatoesDbContext \
		--context-dir Context --context-namespace RottenPotatoes.Data.Context \
		--output-dir Entities --namespace RottenPotatoes.Data.Entities \
		--no-onconfiguring --force

api: ## Starter API'et på http://localhost:8080/swagger
	@# .NET SDK-imaget sætter ASPNETCORE_HTTP_PORTS=8080, så Kestrel lytter på alle interfaces.
	dotnet run --project $(API) --no-launch-profile

migrator: ## Migrerer: TARGET=mongo|neo4j. Klargør eksisterende data: TARGET=mongo-views|mongo-indexes|neo4j-schema|neo4j-auth
	dotnet run --project $(MIGRATOR) -- $(TARGET)

else
# ---------------------------------------------------------------------------
# På værten (Windows, macOS, Linux): kun simple docker compose-kald, så
# recipes virker i både sh og cmd.exe.
# ---------------------------------------------------------------------------

# Integrationstesten bruger sin egen Compose-konfiguration og kræver ikke en lokal .env.
ifneq ($(MAKECMDGOALS),integration-test)
# Compose læser passwords fra .env. Stop med en klar besked, hvis filen mangler.
ifeq ($(wildcard .env),)
$(error .env mangler i projektmappen. Opret den med: cp .env.example .env)
endif

# .env er KEY=VALUE og kan læses direkte af make (bruges kun til API_HOST_PORT her).
# Som i Compose vinder en miljøvariabel i shellen over værdien i .env.
SHELL_API_HOST_PORT := $(API_HOST_PORT)
include .env
API_HOST_PORT := $(or $(SHELL_API_HOST_PORT),$(API_HOST_PORT),8080)
endif

CONTAINER_TARGETS := help restore build clean db-status db-import db-apply mysql-users db-backup scaffold

.PHONY: up down api migrator db-users mongo-users mongo-reset mongo-dump mongo-load neo4j-dump neo4j-load cloud-mysql cloud-migrate integration-test $(CONTAINER_TARGETS)

integration-test:
	bash tests/integration/run.sh

up:
	docker compose up -d --wait mysql mongo neo4j

# Uden -v: named volumes (databasedata) bevares.
down:
	docker compose down

# --service-ports publicerer containerens port 8080 på værtens API_HOST_PORT (.env).
# Loggen inde fra containeren viser "http://[::]:8080" – det er containerens port, ikke værtens.
api:
	@echo Swagger UI: http://localhost:$(API_HOST_PORT)/swagger - stop med Ctrl+C
	docker compose run --rm --service-ports api make api

migrator:
	docker compose run --rm migrator make migrator $(if $(TARGET),TARGET=$(TARGET))

# Skyen: Compose-servicen "cloud" læser .env.cloud (se docs/cloud-deployment.md).
CLOUD_ENV = $(if $(wildcard .env.cloud),,$(error .env.cloud mangler. Opret den med: cp .env.cloud.example .env.cloud))

cloud-mysql:
ifeq ($(CONFIRM),yes)
	$(CLOUD_ENV)docker compose run --rm cloud make cloud-mysql
else
	@echo Erstatter databasen rotten_potatoes i Azure med MySQL-dumpet. Bekræft med: make cloud-mysql CONFIRM=yes
	@exit 2
endif

cloud-migrate:
	$(CLOUD_ENV)docker compose run --rm cloud make migrator $(if $(TARGET),TARGET=$(TARGET))

db-users: mysql-users mongo-users

mongo-users:
	docker compose exec -T mongo mongosh --quiet --nodb --file /opt/rotten-potatoes/mongodb-security/01_users_and_privileges.js

# Sletter MongoDB-databasen, så migratoren kan køre igen. Kræver CONFIRM=yes.
# mongosh køres direkte i mongo-containeren uden "sh -c" og med brugernavn/password fra .env
# (inkluderet ovenfor), så der ikke er anførselstegn inde i anførselstegn. Derfor virker
# kommandoen ens i PowerShell, cmd og bash.
MONGO_DB_NAME := $(or $(MONGO_DATABASE),RottenPotatoes)
mongo-reset:
ifeq ($(CONFIRM),yes)
	@echo Sletter MongoDB-databasen $(MONGO_DB_NAME) ...
	@docker compose exec mongo mongosh --quiet -u $(MONGO_ROOT_USERNAME) -p $(MONGO_ROOT_PASSWORD) --authenticationDatabase admin $(MONGO_DB_NAME) --eval "db.dropDatabase()"
	@echo Færdig. Migrér igen med: make migrator TARGET=mongo
else
	@echo Sletter ALLE data i MongoDB-databasen $(MONGO_DB_NAME). Bekræft med: make mongo-reset CONFIRM=yes
	@exit 2
endif

# Dumps til aflevering og hurtig opsætning uden migrator. Filerne ligger i projektmappen og er
# monteret som /dumps i containerne (compose.yaml). MongoDB-brugere og Neo4j's login er ikke med.
MONGO_ARCHIVE := rotten_potatoes.archive.gz
MONGO_ROOT := -u $(MONGO_ROOT_USERNAME) -p $(MONGO_ROOT_PASSWORD) --authenticationDatabase admin
# Ejer af dumpfilerne på Linux: din bruger (DEV_UID/DEV_GID i .env).
DEV_OWNER := $(or $(DEV_UID),1000):$(or $(DEV_GID),1000)

# mongodump køres som din bruger, så filen ejes af dig på Linux.
mongo-dump:
	@echo Dumper MongoDB-databasen $(MONGO_DB_NAME) til database/mongodb/dump/$(MONGO_ARCHIVE) ...
	@docker compose exec -T -u $(DEV_OWNER) mongo mongodump --quiet $(MONGO_ROOT) --db $(MONGO_DB_NAME) --gzip --archive=/dumps/$(MONGO_ARCHIVE)
	@echo Færdig.

# Sletter databasen først, så ingen gamle dokumenter (fx id-tællere fra API'et) bliver tilbage.
mongo-load:
ifeq ($(CONFIRM),yes)
	@echo Erstatter MongoDB-databasen $(MONGO_DB_NAME) med database/mongodb/dump/$(MONGO_ARCHIVE) ...
	@docker compose exec -T mongo mongosh --quiet $(MONGO_ROOT) $(MONGO_DB_NAME) --eval "db.dropDatabase()"
	@docker compose exec -T mongo mongorestore --quiet $(MONGO_ROOT) --nsInclude "$(MONGO_DB_NAME).*" --gzip --archive=/dumps/$(MONGO_ARCHIVE)
	@echo Færdig. Opret API-konti, hvis de mangler: make mongo-users
else
	@echo Sletter ALLE data i MongoDB-databasen $(MONGO_DB_NAME) og indlæser dumpet. Bekræft med: make mongo-load CONFIRM=yes
	@exit 2
endif

# Neo4j Community kan kun dumpe og indlæse en stoppet database. neo4j-admin køres derfor i en
# midlertidig container med samme data-volume, og Neo4j startes igen bagefter. Den køres som root,
# så den kan skrive i projektmappen på Linux; bagefter gives /data tilbage til brugeren neo4j og
# dumpfilen til din bruger (DEV_OWNER; ignoreres, hvor Docker ikke understøtter chown).
NEO4J_ADMIN := docker compose run --rm --no-deps --user root --entrypoint sh neo4j -c

neo4j-dump:
	@echo Stopper Neo4j og dumper databasen neo4j til database/neo4j/dump/neo4j.dump ...
	docker compose stop neo4j
	$(NEO4J_ADMIN) "neo4j-admin database dump neo4j --to-path=/dumps --overwrite-destination=true && chown -R neo4j:neo4j /data && { chown $(DEV_OWNER) /dumps/neo4j.dump 2>/dev/null || true; }"
	docker compose up -d --wait neo4j
	@echo Færdig.

neo4j-load:
ifeq ($(CONFIRM),yes)
	@echo Stopper Neo4j og erstatter databasen neo4j med database/neo4j/dump/neo4j.dump ...
	docker compose stop neo4j
	$(NEO4J_ADMIN) "neo4j-admin database load neo4j --from-path=/dumps --overwrite-destination=true && chown -R neo4j:neo4j /data"
	docker compose up -d --wait neo4j
	@echo Færdig.
else
	@echo Sletter ALLE data i Neo4j-databasen neo4j og indlæser dumpet. Bekræft med: make neo4j-load CONFIRM=yes
	@exit 2
endif

$(CONTAINER_TARGETS):
	docker compose run --rm dev make $@ $(if $(DUMP),DUMP=$(DUMP)) $(if $(CONFIRM),CONFIRM=$(CONFIRM)) $(if $(FILE),FILE=$(FILE))

endif
