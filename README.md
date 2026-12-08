# Rotten Potatoes

Rotten Potatoes er en webapplikation til film og serier, hvor brugere kan give ratings og skrive anmeldelser.
Projektet laves i faget *Databases for Developers* på EK:

- **Mandatory 1:** relationel MySQL-database med testdata.
- **Mandatory 2:** ASP.NET Core Web API med EF Core (Database First), samt en migrator fra MySQL til MongoDB og Neo4j.

| Del | Teknologi |
|---|---|
| API | ASP.NET Core Web API (.NET 10), Swagger UI, EF Core (MySQL), MongoDB.Driver 3.14.0 |
| ORM | EF Core 9.0.23 + Pomelo.EntityFrameworkCore.MySql 9.0.0 |
| Migrator | .NET 10 console app, MongoDB.Driver 3.14.0, Neo4j.Driver 6.5.1 |
| Databaser | MySQL 8.4 LTS, MongoDB 8.0, Neo4j 2026.10 Community |
| Værktøjer | Docker Compose V2, GNU Make |

```text
src/RottenPotatoes.Api        Web API (Controllers, DTOs, Services/MySql + Services/Mongo, Interfaces)
src/RottenPotatoes.Data       EF Core DbContext + scaffoldede entities, MongoDB-dokumenter (Mongo/)
src/RottenPotatoes.Migrator   Migrator (MySQL -> MongoDB og Neo4j)
database/mysql/init           MySQL-dump (importeres ved første start)
database/mysql/security       SQL-scripts til brugere og rettigheder
database/mongodb/design       Eksisterende MongoDB-design
database/neo4j/design         Eksisterende Neo4j-design
docs/database-mapping.md      Mapping MySQL -> MongoDB/Neo4j
```

Alle kommandoer er ens på Windows 11 (PowerShell), Linux og macOS: `make <target>`.
Lokalt skal kun **Docker**, **Git** og **GNU Make** være installeret.
Makefile kalder selv `docker compose` og kører arbejdet i en dev-container, som har .NET SDK, EF CLI og MySQL-klient.
I skal ikke installere .NET lokalt.

## 1. Installér Docker og Make

| OS | Docker | GNU Make |
|---|---|---|
| Windows 11 | [Docker Desktop](https://docs.docker.com/desktop/setup/install/windows-install/) med WSL 2-backend | `winget install ezwinports.make`, og genstart derefter terminalen |
| macOS (Apple Silicon og Intel) | [Docker Desktop](https://docs.docker.com/desktop/setup/install/mac-install/) | `xcode-select --install` |
| Aurora Linux (Fedora Atomic) | Forinstalleret i Aurora-DX, ellers [Docker Engine til Fedora](https://docs.docker.com/engine/install/fedora/). Tilføj dig selv til `docker`-gruppen | Forinstalleret |

Tjek at begge dele virker:

```bash
docker compose version
make --version
```

## 2. Hent projektet

Fra afleveringspakken: pak ZIP-filen ud, og åbn mappen `RottenPotatoes`. Den indeholder kildekoden og dumps til alle tre databaser.

Du kan også klone projektets offentlige GitHub-repo. Dumps til MySQL, MongoDB og Neo4j ligger i
[Git LFS](https://git-lfs.com/), da de er for store til almindelig Git (Neo4j-dumpet er over GitHubs
grænse på 100 MB). Git for Windows har LFS med; på macOS/Linux installeres `git-lfs` først:

```bash
git lfs install
git clone https://github.com/Nuggitt/RottenPotatoes.git
cd RottenPotatoes
```

Har du klonet uden LFS, er dumpfilerne kun små tekstpegere. Hent dem med `git lfs pull`.

`.gitattributes` sørger for LF-linjeskift, også på Windows. Det er nødvendigt, fordi Makefile og scripts køres i Linux-containere.

## 3. Opret `.env`

```bash
cp .env.example .env
```

Skift passwords i `.env`. Filen er git-ignoreret og må aldrig committes.

Har du en `.env` fra tidligere, så tilføj manglende variabler fra `.env.example` uden at ændre eksisterende passwords. MongoDB kræver nu `RP_MONGO_API_PASSWORD`, `RP_MONGO_MIGRATOR_PASSWORD`, `RP_MONGO_READER_PASSWORD` og `RP_MONGO_CATALOG_READER_PASSWORD`.

- **Linux:** sæt `DEV_UID`/`DEV_GID` til outputtet af `id -u` og `id -g`, så filer i projektmappen ejes af dig. Med rootless Docker eller Podman sættes begge til `0`.
- **Porte:** databaserne bindes kun til `127.0.0.1`. Er en port optaget, fx af en anden Neo4j-container på 7474/7687, så skift den i `.env`.

## 4. Start databaserne

```bash
make up
```

Opret brugere til både MySQL og MongoDB med `make db-users` efter MySQL-importen i næste afsnit.

| Service | Fra værten | Fra containere |
|---|---|---|
| MySQL | `127.0.0.1:3306` | `mysql:3306` |
| MongoDB | `127.0.0.1:27017` | `mongo:27017` |
| Neo4j Browser | http://localhost:7474 (bruger `neo4j`) | `neo4j:7474` |
| Neo4j Bolt | `bolt://localhost:7687` | `bolt://neo4j:7687` |

Første kørsel bygger dev-imaget. Efter ændringer i `Dockerfile.dev`: `docker compose build dev`.

Bruger I også en editor med .NET på jeres maskine (VS Code, Rider, Visual Studio), deler den ikke build-filer med dev-containeren. Editoren bruger `bin/` og `obj/`, mens containeren bygger til `.container-build/`. Det styres af `Directory.Build.props`. Får editoren fejlen `NETSDK1064`, så kør `make clean` og genindlæs projektet.

## 5. Importér MySQL-data

Dumpet `database/mysql/init/rotten_potatoes_full_dump.sql` følger med repoet (Git LFS) og afleveringspakken.
Dumpet er testet på MySQL 8.4: 22 tabeller, 2 views, 2 functions, 4 procedures, 1 trigger og 1 event.

**Ny database (anbefalet):** Når volumen er tom, importerer MySQL automatisk `*.sql` fra `database/mysql/init/` ved første `make up` (ca. 30 sekunder). `make up` venter, til importen er færdig.

**Eksisterende database:** Den automatiske import kører ikke igen. Importér manuelt:

```bash
make db-import DUMP=database/mysql/init/rotten_potatoes_full_dump.sql
```

Hvis databasen allerede har tabeller, stopper kommandoen. Dumpet indeholder `DROP TABLE IF EXISTS` og overskriver derfor eksisterende tabeller. Tag backup (afsnit 13) og bekræft eksplicit:

```bash
make db-import DUMP=database/mysql/init/rotten_potatoes_full_dump.sql CONFIRM=yes
```

### Database-brugere og ændringer fra Mandatory 2

Kør disse efter hver import eller nulstilling. De kan køres igen uden at ændre data. Kør `make db-users`
efter ændringsscripts, da læsebrugeren `rp_catalog_reader` får adgang til tabellen fra ændring 07:

```bash
make db-apply FILE=database/mysql/changes/01_user_activity_triggers.sql  # ændringsscripts i nummerorden
make db-apply FILE=database/mysql/changes/02_roles.sql
make db-apply FILE=database/mysql/changes/03_archive_event_transaction.sql
make db-apply FILE=database/mysql/changes/04_rating_average_triggers.sql
make db-apply FILE=database/mysql/changes/05_series_average.sql
make db-apply FILE=database/mysql/changes/06_rating_procedures.sql
make db-apply FILE=database/mysql/changes/07_movie_review_summaries.sql
make db-users                                                         # MySQL- og MongoDB-brugere med mindst mulige rettigheder
make db-status                                                           # alle brugere skal stå som OK
```

| Script | Ændring |
|---|---|
| `security/01_users_and_privileges.sql` | Brugerne `rp_api`, `rp_migrator`, `rp_reader` og `rp_catalog_reader` (se afsnit 12). Bruges både lokalt og i Azure |
| `security/02_backup_user.sql` | Brugeren `rp_backup` (kun lokalt; Azure-admin kan ikke give `SHOW_ROUTINE`). Begge scripts køres af `make db-users`, der indsætter passwords fra `.env` |
| `changes/01_user_activity_triggers.sql` | Triggers, der logger hver ny rating og hvert nyt review i `UserActivity` (`Rating`, `Review`) |
| `changes/02_roles.sql` | Tabellen `Roles` (`User`, `Admin`), kolonnen `Users.RoleId` og admin-brugeren (se afsnit 8) |
| `changes/03_archive_event_transaction.sql` | Eventet `ArchiveOldUserActivity` flytter gammel aktivitet til arkivet i én transaktion (alt eller intet) |
| `changes/04_rating_average_triggers.sql` | Triggers, der genberegner `Movies.AverageRating`, når en rating rettes eller slettes (`AFTER UPDATE`/`AFTER DELETE`) |
| `changes/05_series_average.sql` | Kolonnen `Series.AverageRating` og triggers (`AI_`/`AU_`/`AD_Ratings_UpdateSeriesAverage`), så serier har gemt gennemsnit som film. Udfylder også gennemsnittet for alle eksisterende film og serier |
| `changes/06_rating_procedures.sql` | `AddMovieRating`/`AddSeriesRating` låser selv titlen (`SELECT ... FOR UPDATE`). Nye procedurer `UpdateRating`, `DeleteRating` og `LockRating` (ret/slet rating; Admin må slette andres). Triggers logger `RatingUpdated` og `RatingDeleted` i `UserActivity` |
| `changes/07_movie_review_summaries.sql` | Tabellen `MovieReviewSummaries` til AI-genererede resuméer af en films anmeldelser (1:1 med `Movies`, slettes med filmen) |

## 6. Byg solution

```bash
make restore
make build
make help
```

## 7. EF Core scaffold (Database First)

Kræver at databaserne kører, og at dumpet er importeret.

```bash
make scaffold
```

Kommandoen genererer entities i `src/RottenPotatoes.Data/Entities/` og `RottenPotatoesDbContext` i `src/RottenPotatoes.Data/Context/`.
Connection string tages fra miljøvariablen `ConnectionStrings__RottenPotatoes`, som `compose.yaml` sætter ud fra `.env`.
Med `--no-onconfiguring` skrives den aldrig ind i den genererede kode, så der ikke kommer passwords i Git.

Scaffold kører med `--force` og overskriver de genererede filer. Læg egen kode i separate `partial`-klasser.
Vi bruger ikke EF Core migrations, fordi databasen allerede findes.

## 8. Start API'et

```bash
make api
```

`make api` skriver adressen først: `Swagger UI: http://localhost:8080/swagger`. Stop med `Ctrl+C`.

Loggen viser bagefter `Now listening on: http://[::]:8080`. Det er porten inde i containeren, ikke den, du skal bruge i browseren.
Porten på din maskine ændres med `API_HOST_PORT` i `.env`, fx `API_HOST_PORT=5000` giver http://localhost:5000/swagger.

### Én API, flere databaser

Hver database har sit eget sæt endpoints. Controllerlogik, DTO'er og servicekontrakter genbruges på tværs af alle tre databaser.

| Endpoints | Services | Database |
|---|---|---|
| `/api/mysql/...` (auth, movies, series, ratings) | `MySqlAuthService`, `MySqlMovieService`, `MySqlSeriesService`, `MySqlRatingService` (EF Core) | MySQL |
| `/api/mongodb/...` (auth, movies, series, ratings) | `MongoAuthService`, `MongoMovieService`, `MongoSeriesService`, `MongoRatingService` (MongoDB.Driver) | MongoDB |
| `/api/neo4j/...` (auth, movies, series, ratings) | `Neo4jAuthService`, `Neo4jMovieService`, `Neo4jSeriesService`, `Neo4jRatingService` (Neo4j.Driver) | Neo4j |

```text
MySqlMoviesController ─┐
MongoMoviesController ─┼─> MoviesControllerBase ─> IMovieService
Neo4jMoviesController ─┘
```

Controllerne vælger deres service med `[FromKeyedServices]` i `Program.cs`.
MongoDB-endpoints kræver, at migratoren har kørt (afsnit 9). Migratoren opretter også de unikke indexes på `users.username`, `users.email` og `ratings { userId, target }`. På en eksisterende database kan indexes oprettes uden nulstilling med `make migrator TARGET=mongo-indexes`.

MongoDB kører som et replica set med én node (`rs0`), fordi transaktioner kræver det. Fx slettes en film og dens ratings i én transaktion.
`compose.yaml` starter replica settet selv. Det virker også med en eksisterende `mongo-data`-volume.

Neo4j understøtter filtrering, sortering, paginering og opslag på id for film og serier samt `/api/neo4j/movies/top`. Søgning i titel og sprog ignorerer store/små bogstaver, men skelner mellem accenter. Film og seriers gennemsnit beregnes ud fra de aktuelle ratings ved læsning. Når en titel slettes, slettes dens ratings og anmeldelser, men ikke brugerne eller deres øvrige ratings.

### Automatisk arkivering i MongoDB og Neo4j

`MongoUserActivityArchiver` og `Neo4jUserActivityArchiver` er baggrundstjenester i API'et, som erstatter
MySQL-eventet `ArchiveOldUserActivity`. De kører ved API-start og derefter dagligt kl. **01.00 UTC**.
Aktiviteter med `createdAt` **før** tidspunktet for kørslen minus 90 dage får sat `archivedAt`.
Præcis 90 dage gamle aktiviteter venter til en senere kørsel.

- Ingen data slettes eller flyttes; aktive og arkiverede aktiviteter ligger i `userActivities` (MongoDB)
  og som `UserActivity`-noder (Neo4j).
- Manglende `archivedAt` betyder aktiv. En eksisterende arkivdato ændres ikke.
- MongoDB opdaterer atomisk pr. dokument; Neo4j opdaterer i transaktioner på 5.000 noder. En delvist
  gennemført kørsel kan genoptages sikkert; parallelle API-instanser overskriver ikke hinandens arkivdatoer.
- API'et skal køre for at arkivere. Efter nedetid indhentes gammel aktivitet ved næste API-start.
- Antal arkiverede aktiviteter og fejl logges. En databasefejl stopper ikke API'et; der forsøges
  igen ved næste daglige kørsel eller genstart. Ingen TTL-index, fordi arkivdata skal bevares.

På en allerede migreret MongoDB-database: kør `make migrator TARGET=mongo-indexes` før `make api`.
Det tilføjer bl.a. indexet `{ archivedAt: 1, createdAt: 1 }` uden at slette data.
I Compass kan aktive aktiviteter ses med `{ archivedAt: null }`, og arkiverede med
`{ archivedAt: { $ne: null } }`.

På en allerede migreret graf: kør `make migrator TARGET=neo4j-schema` for at oprette indexet på
`UserActivity.createdAt`. Aktive aktiviteter findes med `MATCH (a:UserActivity) WHERE a.archivedAt IS NULL RETURN a`.

### AI-berigelse: resuméer af anmeldelser

API'et kan lave et resumé af, hvad publikum roser og kritiserer ved en film. Det sender filmens titel,
antal ratings, gennemsnit og de 25 nyeste anmeldelser (tekst og score, ingen brugeroplysninger) til en
lokal Ollama-model og gemmer resultatet i databasen. `{db}` er `mysql`, `mongodb` eller `neo4j`.

| Endpoint | Kræver | Gør |
|---|---|---|
| `POST /api/{db}/movies/{id}/review-summary` | `Admin` | Genererer et nyt resumé og erstatter det forrige |
| `GET /api/{db}/movies/{id}/review-summary` | – | Læser det gemte resumé uden at kalde AI (404, hvis der ikke er et) |

| Database | Gemmes som |
|---|---|
| MySQL | Tabellen `MovieReviewSummaries` (ændringsscript 07, afsnit 5) |
| MongoDB | Feltet `reviewSummary` indlejret i filmdokumentet |
| Neo4j | `(Movie)-[:HAS_REVIEW_SUMMARY]->(ReviewSummary)` |

Migratoren kopierer resuméerne fra MySQL. Resuméet slettes sammen med filmen i alle tre databaser.

Opsætning i `.env`: `OLLAMA_BASE_URL`, `OLLAMA_MODEL` (fx `qwen3.5:9b`) og `OLLAMA_ENABLED=true`.
API'et kører i Docker, så `localhost` peger på containeren og ikke på din pc:

| Ollama kører | `OLLAMA_BASE_URL` |
|---|---|
| På din egen pc (`ollama serve`) | `http://host.docker.internal:11434` |
| På en anden pc via Tailscale | `http://100.x.y.z:11434` (pc'en skal være tændt og på Tailscale) |

Modellen skal være hentet (`ollama pull <model>`), og `make api` skal genstartes efter ændringer i `.env`.
Med `OLLAMA_ENABLED=false` svarer `POST` 503, mens gemte resuméer stadig kan læses. Svarer Ollama
ikke, giver `POST` også 503, og API-loggen viser årsagen. En film uden anmeldelser giver 409.

### Login og roller

| Rolle | Må |
|---|---|
| Ikke logget ind | Se film og serier (GET) |
| `User` | + give ratings og skrive reviews |
| `Admin` | + oprette, rette og slette film og serier |

Admin til udvikling (oprettes af `02_roles.sql`): brugernavn **`admin`**, password **`RottenAdmin123`**. Passwordet er fælles og står som hash i Git, så det skal skiftes, før systemet kommer i drift.
De 20.000 testbrugere fra dumpet kan ikke logge ind (de har intet rigtigt password). Opret en almindelig bruger med `POST /api/{mysql,mongodb,neo4j}/auth/register`.

Hver database har sine egne brugere. En JWT virker kun på beskyttede endpoints i den database, den blev udstedt til. Migrerede brugere kan logge ind med deres MySQL-password på migreringstidspunktet.

Sådan tester du i Swagger:
1. `POST /api/neo4j/auth/login` (eller `/api/mysql/auth/login` / `/api/mongodb/auth/login`) med `{"username": "admin", "password": "RottenAdmin123"}` → kopiér `token` fra svaret.
2. Klik **Authorize** øverst til højre, indsæt tokenet og klik *Authorize*.
3. Nu sendes tokenet med alle kald. Uden token giver beskyttede endpoints **401**, med forkert rolle eller database **403**.

| Endpoint (`{db}` = `mysql`, `mongodb` eller `neo4j`) | Kræver |
|---|---|
| `POST /api/{db}/auth/register`, `POST /api/{db}/auth/login` | – |
| `GET /api/{db}/auth/me`, `POST /api/{db}/auth/logout` | Login i samme database |
| `POST`/`PUT`/`DELETE` på `/api/{db}/movies` og `/api/{db}/series` | `Admin` i samme database |
| Opret/ret/slet ratings og opret reviews | Login i samme database; kun egne ratings, bortset fra at `Admin` må slette andres |

Tokenet (JWT) gælder i 60 minutter og signeres med `JWT_SECRET` fra `.env`. Login og logout logges i databasens brugeraktivitet; klienten smider selv tokenet væk.

### Postman

`postman/` har en collection med alle endpoints for MySQL og MongoDB og et lokalt environment:

1. Importér `postman/RottenPotatoes.postman_collection.json` og `postman/RottenPotatoes.local.postman_environment.json` i Postman.
2. Vælg environmentet **Rotten Potatoes (local)** øverst til højre. Ret `baseUrl`, hvis `API_HOST_PORT` i `.env` ikke er 8080.
3. Kør **Auth** i mappen MySQL eller MongoDB først. *Login user* og *Login admin* gemmer tokens i environmentet (`mysqlToken`, `mysqlAdminToken`, `mongodbToken`, `mongodbAdminToken`), og de andre requests bruger dem automatisk.

*Create* gemmer det nye id (fx `mysqlCreatedMovieId`), som *Update* og *Delete* bruger. Mappen *Security* viser de forventede fejl (401, 403, 400, 404 og injection uden resultater).
Hele collectionen kan køres i Collection Runner, og den kan køres flere gange i træk, fordi de oprettede film, serier og ratings slettes igen.

### Integrationstest mod alle tre databaser

```bash
make integration-test
```

Kør fra værten med Docker Compose og Bash (Git Bash på Windows). Der kræves hverken lokal `.env`,
Node.js, Newman eller det store MySQL-dump. Testen bruger et separat Compose-projekt uden
publicerede porte. Den indlæser `tests/integration/mysql/00_fixture.sql`, kører de almindelige
MySQL-ændringsscripts og migrerer testdataene til MongoDB og Neo4j. Containere og datavolumes
fjernes igen, også hvis testen fejler.

Newman kører `postman/RottenPotatoes.integration.postman_collection.json` med
`postman/RottenPotatoes.integration.databases.json`. Samme forløb verificerer den migrerede
film og dens genre, admin-login, oprettelse og sletning af film, rating med anmeldelse,
afvisning af dubletter og forkert ejer samt gennemsnittet efter ændring. Hvis en assertion
fejler, afsluttes kommandoen med en fejlkode.

## 9. Kør migratoren

Kør `make db-users` efter opsætningen i afsnit 5, hvis databasebrugerne ikke er oprettet endnu. Brugerne kan også oprettes på eksisterende databaser uden ny migrering.

```bash
make migrator
```

| Kommando | Gør |
|---|---|
| `make migrator TARGET=mongo` | MySQL → MongoDB (ca. 30 sekunder) |
| `make migrator TARGET=mongo-views` | Opret/opdatér kun MongoDB-views; eksisterende data bevares |
| `make migrator TARGET=mongo-indexes` | Opret manglende MongoDB-indexes; eksisterende data bevares |
| `make migrator TARGET=neo4j` | MySQL → Neo4j (ca. 2 minutter) |
| `make migrator TARGET=neo4j-schema` | Klargør id-sekvenser og constraints på en eksisterende graf |
| `make migrator TARGET=neo4j-auth` | Klargør skemaet og tilføjer manglende loginfelter fra MySQL til eksisterende grafbrugere |
| `make migrator` | Begge, først MongoDB |

Mongo-migreringen opretter også de read-only views `movieRatingOverview` og `seriesRatingOverview`.
Har du allerede migreret data, så kør `make migrator TARGET=mongo-views` **uden at nulstille databasen**.
Views kan læses i Compass under `RottenPotatoes` (opdatér listen). De viser `_id`, `title`, `averageRating`
og `numberOfRatings`, også for titler uden ratings (0 i begge talfelter). Beregningen sker ved hver læsning.
`GET /api/mongodb/movies/top?limit=10` bruger film-viewet og udelader film uden ratings.

En ny Neo4j-migrering inkluderer loginfelter og opsætter grafens skema automatisk. Kør `make migrator TARGET=neo4j-auth` på en ældre graf med samme MySQL-kilde. Den tilføjer kun loginfelter til eksisterende brugere uden hash, når id, brugernavn og rolle matcher MySQL. Den opretter ikke brugere og overskriver ikke eksisterende hashes. Ingen ny migrering eller nulstilling er nødvendig.

Hvis grafen allerede understøtter login, kan I nøjes med `make migrator TARGET=neo4j-schema` før første skrivning til serier, ratings og anmeldelser. Den klargør de nye id-sekvenser uden at slette eksisterende data.

Den fulde migrering sletter eller genopretter aldrig data. Hvis måldatabasen allerede har data, stopper den, før der skrives noget.
Vil du migrere igen, skal du selv nulstille databasen først. Det sletter **alle** data i den:

```bash
# MongoDB (virker ens i PowerShell, cmd og bash)
make mongo-reset CONFIRM=yes

# Neo4j (fjerner kun Neo4j-containeren og dens data-volume, derefter startes den tom igen)
docker compose rm -sf neo4j
docker volume rm rotten-potatoes_neo4j-data
make up
```

### Alternativ: indlæs MongoDB og Neo4j fra dumps

Repoet har dumps af begge databaser efter en fuld migrering (`database/mongodb/dump/`,
`database/neo4j/dump/`). De giver samme data som `make migrator` uden at køre migratoren.
Begge kommandoer **erstatter** den nuværende database og kræver derfor `CONFIRM=yes`:

```bash
make mongo-load CONFIRM=yes   # sletter MongoDB-databasen og indlæser dumpet (ca. 10 sekunder)
make mongo-users              # MongoDB-konti er ikke med i dumpet
make neo4j-load CONFIRM=yes   # stopper Neo4j, indlæser dumpet og starter Neo4j igen (ca. 25 sekunder)
```

Lav nye dumps af jeres lokale databaser med `make mongo-dump` og `make neo4j-dump`. Neo4j Community kan
kun dumpe en stoppet database, så `make neo4j-dump` stopper Neo4j kortvarigt.

Mapping og designbeslutninger: `docs/database-mapping.md`. Se resultatet:

- **MongoDB Compass:** brug fx `mongodb://rp_mongo_catalog_reader@localhost:27017/RottenPotatoes?directConnection=true` og angiv kontoens password fra `.env`. Brug jeres databasenavn, hvis I har ændret `MONGO_DATABASE`. `directConnection=true` er nødvendig, fordi replica settets medlem hedder `mongo:27017`, som kun kendes inde i Docker-netværket.
- **Neo4j Browser:** http://localhost:7474 (bruger `neo4j`, password `NEO4J_PASSWORD` fra `.env`). Eksempel-queries ligger i `database/neo4j/design/example-queries.cypher`

## 10. Stop containerne

```bash
make down
```

`make down` fjerner containere og netværk. Data i volumes bevares.

## 11. Undgå at slette data

Data ligger i named volumes: `rotten-potatoes_mysql-data`, `rotten-potatoes_mongo-data` og `rotten-potatoes_neo4j-data`.

| Kommando | Data |
|---|---|
| `make down` / `docker compose stop` / `docker compose down` | bevares |
| `docker compose down -v` | **SLETTES permanent** (alle databaser) |
| `docker volume rm` / `docker volume prune` | **SLETTES** |

Der er bevidst ingen make-kommando, som sletter volumes. Brug kun `docker compose down -v`, hvis du vil starte forfra. MySQL importerer så dumpet igen ved næste `make up`.

## 12. Sikkerhed

- Passwords ligger kun i `.env` og når .NET via miljøvariabler (`ConnectionStrings__RottenPotatoes` osv.). `appsettings.json` indeholder ingen hemmeligheder.
- Databaseportene bindes kun til `127.0.0.1`.
- SQL injection: brug EF Core LINQ eller `FromSql`/`ExecuteSql` med interpolerede parametre. Byg aldrig SQL med strengsammensætning. I Neo4j bruges Cypher-parametre (`$id`).
- **Mindst mulige rettigheder:** hvert program har sin egen MySQL-bruger (`database/mysql/security/`, oprettes med `make db-users`):

| Bruger | Rettigheder på `rotten_potatoes` | Bruges af |
|---|---|---|
| `rp_api` | `SELECT, INSERT, UPDATE, DELETE, EXECUTE`. Ingen `CREATE`, `ALTER`, `DROP` eller `TRIGGER` | API'et |
| `rp_migrator` | Kun `SELECT` | Migratoren |
| `rp_backup` | `SELECT, SHOW VIEW, TRIGGER, EVENT, LOCK TABLES` + global `SHOW_ROUTINE` | `make db-backup` (kun lokalt) |
| `rp_reader` | Kun `SELECT` på alle tabeller og views, inklusive `Users` | Læseadgang til rapporter og fejlsøgning |
| `rp_catalog_reader` | `SELECT` på film, serier, personer, genrer, priser, streamingtjenester, junction-tabellerne, rating-views og `MovieReviewSummaries`. Ingen adgang til `Users`, `Ratings`, `Reviews`, `UserActivity`, `UserActivityArchive` og `Roles` | Begrænset læseadgang uden følsomme data (som `rp_mongo_catalog_reader`) |
| `rp_app` | Alle (oprettes af Docker) | Kun udvikling (`make scaffold`) |
| `root` | Alt | Administration (`db-import`, `db-apply`, `db-users`) |

  Selv hvis en SQL injection slap igennem, ville MySQL afvise fx `DROP TABLE` fra API'et.

### MongoDB-brugere

`make db-users` opretter eller opdaterer konti og roller i både MySQL og MongoDB. For MongoDB bruger kommandoen root til at opsætte kontiene på `MONGO_DATABASE`. Ved passwordskift: opdatér `.env`, kør `make up`, og kør derefter `make db-users`. Brug `make mysql-users` eller `make mongo-users`, hvis du kun vil opdatere én database. Applikationsdata ændres ikke. Databasekontiene er adskilt fra API-login og rollerne `User` og `Admin`.

| Konto | Rettigheder |
|---|---|
| `MONGO_ROOT_USERNAME` | Fuld administration. Bruges til opsætning og ikke af API eller migrator. |
| `rp_mongo_api` | Læser og skriver kun de collections, API'et bruger, med særskilte rettigheder pr. collection. Kan læse film-rating-viewet, men ikke ændre indekser, views eller databasebrugere. |
| `rp_mongo_migrator` | Læser måldatabasen for at kontrollere, at den er tom, indsætter migrerede dokumenter og opretter indekser og views. Må ikke slette data. |
| `rp_mongo_reader` | Læseadgang til hele databasen, inklusive `users`. |
| `rp_mongo_catalog_reader` | Læser film, serier og rating-views. Kan ikke læse `users`, `ratings` eller `userActivities`. |

Prøv efter migrering med kataloglæserens password:

```bash
mongosh "mongodb://rp_mongo_catalog_reader@localhost:27017/RottenPotatoes?directConnection=true" --password
```

`db.movies.findOne()` skal lykkes; `db.users.findOne()` skal afvises med `Unauthorized`.
Sæt database og port i URI'en, hvis de afviger fra standarden. API og migrator får hver deres
`ConnectionStrings__MongoDb` fra deres respektive Compose-services. På Atlas oprettes
konti og roller separat i Atlas; `make db-users` sætter MongoDB-brugerne op i lokal Compose.

## 13. Backup af MySQL

Fuld backup (tabeller, data, views, triggers, procedures, functions og events) til `backups/` (git-ignoreret), taget som `rp_backup`:

```bash
make db-backup
```

Gendan fra en backup. Det overskriver den nuværende database, så tag en ny backup først, hvis du er i tvivl:

```bash
make db-import DUMP=backups/rotten_potatoes_<dato_tid>.sql CONFIRM=yes
```

## 14. Cloud-deployment

API'et kører i Azure App Service med Azure Database for MySQL, MongoDB Atlas og Neo4j AuraDB Free.
Trin-for-trin-guide, arkitektur og begrænsninger: [`docs/cloud-deployment.md`](docs/cloud-deployment.md).

```bash
cp .env.cloud.example .env.cloud   # forbindelser og passwords til skyen (git-ignoreret)
make cloud-mysql CONFIRM=yes       # MySQL-dump, ændringsscripts og brugere i Azure
make cloud-migrate                 # Azure MySQL -> Atlas og AuraDB (Neo4j: kun 80.000 ratings, se guiden)
```

API'et udrulles med GitHub Actions (*Actions → Deploy API*). Swagger UI er også slået til i skyen.

## Fælles kommandoer

| Kommando | Funktion |
|---|---|
| `make up` | Start MySQL, MongoDB og Neo4j |
| `make down` | Stop containerne (data bevares) |
| `make help` | Vis alle targets |
| `make restore` / `make build` / `make clean` | Restore, byg, ryd op |
| `make db-status` | Tjek databaseforbindelser og -brugere |
| `make integration-test` | Kør Newman mod isolerede MySQL-, MongoDB- og Neo4j-databaser |
| `make db-import DUMP=<fil> [CONFIRM=yes]` | Importér MySQL-dump eller gendan backup |
| `make db-users` | Opret/opdatér MySQL- og MongoDB-brugere fra `.env` |
| `make mysql-users` / `make mongo-users` | Opret/opdatér brugere i kun én database |
| `make db-apply FILE=<fil>` | Kør et ændringsscript |
| `make db-backup` | Backup af MySQL til `backups/` |
| `make scaffold` | Generér EF Core entities |
| `make api` | Start API'et (http://localhost:8080/swagger) |
| `make migrator` | Kør migratoren |
| `make mongo-reset CONFIRM=yes` | Slet MongoDB-databasen før en ny migrering |
| `make mongo-load CONFIRM=yes` / `make neo4j-load CONFIRM=yes` | Erstat MongoDB/Neo4j med dumpet fra repoet |
| `make mongo-dump` / `make neo4j-dump` | Dump MongoDB/Neo4j til `database/*/dump/` |
| `make cloud-mysql CONFIRM=yes` / `make cloud-migrate` | Indlæs og migrér data i skyen (`.env.cloud`, se afsnit 14) |

Generelle udviklingskommandoer kan også køres med `docker compose run --rm dev make <target>`.
Brug `make api` og `make migrator` fra værten, så de får hver sin MongoDB-konto.
