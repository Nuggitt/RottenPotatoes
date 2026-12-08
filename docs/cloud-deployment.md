# Cloud-deployment

API'et kører i Azure App Service og bruger tre administrerede databaser:

| Del | Tjeneste | Plan |
|---|---|---|
| API | Azure App Service (Linux, .NET 10) | Free F1 eller Basic B1 (Azure for Students-kredit) |
| MySQL | Azure Database for MySQL – flexible server | Burstable B1ms (Azure for Students-kredit) |
| MongoDB | MongoDB Atlas | Free cluster (512 MB; jeres data fylder ca. 176 MB) |
| Neo4j | Neo4j AuraDB | Free (højst 200.000 noder og 400.000 relationer) |

```mermaid
flowchart LR
  user[Postman / Swagger] -->|HTTPS| api[Azure App Service<br/>RottenPotatoes.Api]
  api -->|TLS| mysql[(Azure Database<br/>for MySQL)]
  api -->|TLS| mongo[(MongoDB Atlas)]
  api -->|TLS| neo4j[(Neo4j AuraDB)]
  dev[Udviklerens pc<br/>make cloud-mysql / cloud-migrate] -.->|engangsopsætning| mysql
  dev -.-> mongo
  dev -.-> neo4j
```

**Begrænsninger i skyen** (dokumenteres i rapporten):

- **Neo4j:** AuraDB Free kan ikke rumme hele grafen (769.000 noder og 1,3 mio. relationer). Migratoren
  overfører derfor alle film, serier, brugere og personer, men kun de første 80.000 ratings og deres
  reviews (`Neo4j__MaxRatings`). Lokalt og i dumpet er alle data med.
- **Neo4j-brugere:** AuraDB Free har kun én databasebruger og ingen roller (samme begrænsning som
  Community Edition, se rapportens afsnit 4.3.6).
- **AI-berigelse** er slået fra i skyen (`Ollama__Enabled=false`), som opgaven tillader. Gemte resuméer kan
  stadig læses.

Følg trinene i rækkefølge. Skriv alle passwords ind i `.env.cloud` (trin 5) undervejs, og brug kun
bogstaver, tal og `_`. Vælg andre passwords end lokalt.

## 1. Konti

- **Azure for Students:** https://azure.microsoft.com/free/students (skolemail, intet kreditkort).
  Opret en *resource group*, fx `rotten-potatoes`, i en europæisk region (fx *Sweden Central* eller *North Europe*).
- **MongoDB Atlas:** https://www.mongodb.com/cloud/atlas/register
- **Neo4j Aura:** https://console.neo4j.io

## 2. Azure Database for MySQL

1. Portalen → *Create a resource* → **Azure Database for MySQL – Flexible Server**.
   - Resource group: `rotten-potatoes`. Server name: fx `rotten-potatoes` (bliver `rotten-potatoes.mysql.database.azure.com`).
   - Workload type: **For development or hobby projects** (Burstable **B1ms**). MySQL version: **8.4** (eller 8.0).
   - Authentication: **MySQL authentication only**. Admin username fx `rpadmin` og et password.
2. **Networking:** *Public access*. Sæt hak i **Allow public access from any Azure service within Azure to this server**
   (så App Service kan forbinde) og **Add current client IP address** (så I kan indlæse data).
3. Når serveren er oprettet: *Settings → Server parameters*:
   - `log_bin_trust_function_creators` = **ON** (kræves for at oprette functions og triggers uden SUPER).
   - `event_scheduler` = **ON** (så eventet `ArchiveOldUserActivity` kører).
   - Gem.

`require_secure_transport` er slået til som standard; alle forbindelser bruger TLS (`SslMode=Required`).

## 3. MongoDB Atlas

1. *Create* → **Free** cluster, provider Azure eller AWS i en europæisk region. Navn fx `rotten-potatoes`.
2. **Database Access → Custom Roles → Add New Custom Role.** Opret tre roller på databasen
   `RottenPotatoes` (samme rettigheder som `database/mongodb/security/01_users_and_privileges.js`):

   | Rolle | Actions | Collections |
   |---|---|---|
   | `rp_api` | `find`, `insert`, `update`, `remove` | `movies`, `series`, `ratings` |
   | | `find`, `insert` | `users` |
   | | `find`, `insert`, `update` | `userActivities`, `counters` |
   | | `find` | `movieRatingOverview` |
   | `rp_migrator` | `find`, `insert` | `movies`, `series` |
   | | `find`, `insert`, `createIndex` | `users`, `ratings`, `userActivities` |
   | | `find` | `counters` |
   | | `createCollection`, `collMod` | `movieRatingOverview`, `seriesRatingOverview` |
   | | `listCollections` | hele databasen (ingen collection) |
   | `rp_catalog_reader` | `find` | `movies`, `series`, `movieRatingOverview`, `seriesRatingOverview` |

3. **Database Access → Add New Database User** (Password):

   | Bruger | Rolle |
   |---|---|
   | `rp_mongo_api` | Custom role `rp_api` |
   | `rp_mongo_migrator` | Custom role `rp_migrator` |
   | `rp_mongo_reader` | Built-in *Only read any database* → begræns til `read@RottenPotatoes` |
   | `rp_mongo_catalog_reader` | Custom role `rp_catalog_reader` |

   Fuld administration har jeres Atlas-konto (rollen *Atlas admin*).
4. **Network Access:** tilføj jeres egen IP (til migreringen). App Service tilføjes i trin 6.
5. *Connect → Drivers* viser cluster-adressen, fx `rotten-potatoes.abcde.mongodb.net`.

## 4. Neo4j AuraDB Free

1. *Create instance* → **AuraDB Free**.
2. Gem filen med credentials (`NEO4J_URI`, `NEO4J_USERNAME`, `NEO4J_PASSWORD`). Passwordet vises kun én gang.
3. AuraDB Free sætter instansen på pause, når den ikke bruges i en periode. Genoptag den i Aura-konsollen
   før en demo.

## 5. Indlæs data i skyen

```bash
cp .env.cloud.example .env.cloud     # udfyld alle værdier (filen er git-ignoreret)
make cloud-mysql CONFIRM=yes         # MySQL-dump, ændringsscripts 01-07 og MySQL-brugere i Azure
make cloud-migrate                   # Azure MySQL -> MongoDB Atlas og AuraDB (Neo4j begrænset til 80.000 ratings)
```

`make cloud-mysql` fjerner `DEFINER=root` fra dumpet (Azure-admin har ikke SUPER, så objekterne ejes af admin)
og opretter `rp_api`, `rp_migrator`, `rp_reader` og `rp_catalog_reader` med passwords fra `.env.cloud`.
Backup-brugeren oprettes ikke: Azure tager selv automatiske backups.
`make cloud-migrate TARGET=mongo` eller `TARGET=neo4j` migrerer kun til én database. Migratoren stopper,
hvis måldatabasen allerede har data.

## 6. Azure App Service

1. Portalen → *Create a resource* → **Web App**.
   - Resource group `rotten-potatoes`, navn fx `rotten-potatoes-api` (bliver `https://rotten-potatoes-api.azurewebsites.net`).
   - Publish: **Code**. Runtime stack: **.NET 10 (LTS)**. Operating system: **Linux**. Samme region som MySQL.
   - Pricing plan: **Free F1** (eller **Basic B1**, hvis F1 er for langsom).
2. *Settings → Environment variables → App settings*:

   | Navn | Værdi |
   |---|---|
   | `ConnectionStrings__RottenPotatoes` | `Server=<host>;Port=3306;Database=rotten_potatoes;User ID=rp_api;Password=<RP_API_PASSWORD>;SslMode=Required` |
   | `ConnectionStrings__MongoDb` | `mongodb+srv://rp_mongo_api:<password>@<cluster>.mongodb.net/RottenPotatoes?retryWrites=true&w=majority` |
   | `MongoDb__DatabaseName` | `RottenPotatoes` |
   | `Neo4j__Uri` | `neo4j+s://<instans>.databases.neo4j.io` |
   | `Neo4j__Username` / `Neo4j__Password` | Fra Aura-filen |
   | `Neo4j__Database` | `neo4j` |
   | `Jwt__Key` | Ny hemmelig nøgle, mindst 32 tegn |
   | `Ollama__Enabled` | `false` |

3. *Settings → Properties → Outbound IP addresses*: tilføj adresserne under **Network Access** i Atlas.
4. Udrulning med GitHub Actions (`.github/workflows/deploy-api.yml`):
   - *Settings → Configuration → General settings*: slå **SCM Basic Auth Publishing Credentials** til.
   - *Overview → Download publish profile*.
   - GitHub-repoet → *Settings → Secrets and variables → Actions*: secret `AZURE_WEBAPP_PUBLISH_PROFILE`
     (indholdet af filen) og variable `AZURE_WEBAPP_NAME` (fx `rotten-potatoes-api`).
   - *Actions → Deploy API → Run workflow*.
5. Åbn `https://<app>.azurewebsites.net/swagger` og log ind med `POST /api/mysql/auth/login`
   (`admin` / `RottenAdmin123`). Prøv også `/api/mongodb/...` og `/api/neo4j/...`.

## 7. Spar på kreditten

- Stop MySQL-serveren, når den ikke bruges (*Overview → Stop*). Azure starter den selv igen efter 30 dage.
- App Service F1 er gratis. Basic B1 koster, så skift tilbage til F1 eller stop appen efter eksamen.
- Atlas Free og AuraDB Free er gratis.
