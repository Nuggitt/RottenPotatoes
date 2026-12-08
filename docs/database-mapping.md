# Database-mapping: MySQL → MongoDB og Neo4j

Kilder:

- **MySQL:** `rotten_potatoes_full_dump.sql` (Mandatory 1), 22 tabeller og 2 views, plus ændringerne i `database/mysql/changes/` (Mandatory 2: tabellen `Roles`, kolonnen `Users.RoleId` og triggers på `Ratings`/`Reviews`).
- **MongoDB:** eksisterende design i `database/mongodb/design/*.json` (eksporteret fra databasen `RottenPotatoes`).
- **Neo4j:** eksisterende design i `database/neo4j/design/constraints.cypher` (eksporteret fra databasen `rottenpotatoes`). Designet indeholder kun labels og id-constraints.

Markeringer:

- **TODO:** beslutning mangler i jeres design.
- **Ikke i design:** MySQL-data, som designet ikke har med. Det kan være et bevidst fravalg; skriv begrundelsen.

---

## 1. MySQL-tabeller

| Tabel | Kolonner | Nøgler / relationer |
|---|---|---|
| Movies | Id, Title, Duration, ReleaseDate, Resume, Language, AgeRating, CreatedAt, UpdatedAt, AverageRating | PK Id |
| Series | Id, Title, ReleaseDate, Resume, Language, AgeRating, Seasons, Episodes, CreatedAt, UpdatedAt, **AverageRating** (ændring 05) | PK Id |
| Actors | Id, Name, DateOfBirth, Biography | PK Id |
| Directors | Id, Name, DateOfBirth, Biography | PK Id |
| Genres | Id, Name | PK Id, UQ Name |
| Awards | Id, Name | PK Id, UQ Name |
| StreamingServices | Id, Name | PK Id, UQ Name |
| Users | Id, Username, Email, PasswordHash, **RoleId**, CreatedAt, UpdatedAt | PK Id, UQ Username, UQ Email, **FK Roles** (Mandatory 2) |
| **Roles** (Mandatory 2) | Id, Name (`1 = User`, `2 = Admin`) | PK Id, UQ Name |
| Ratings | Id, UserId, MovieId, SeriesId, Score, CreatedAt, UpdatedAt | FK Users, Movies, Series. Præcis én af MovieId/SeriesId |
| Reviews | Id, RatingId, Content, CreatedAt, UpdatedAt | FK Ratings (1:1, UQ RatingId) |
| UserActivity | Id, UserId, ActivityType, ActivityAt | FK Users |
| UserActivityArchive | Id, UserId, ActivityType, ActivityAt, ArchivedAt | ingen FK (fyldes af eventet ArchiveOldUserActivity) |
| MovieActors / SeriesActors | MovieId/SeriesId, ActorId | junction (M:N) |
| MovieDirectors / SeriesDirectors | MovieId/SeriesId, DirectorId | junction (M:N) |
| MovieGenres / SeriesGenres | MovieId/SeriesId, GenreId | junction (M:N) |
| MovieAwards / SeriesAwards | MovieId/SeriesId, AwardId | junction (M:N) |
| MovieStreamingServices / SeriesStreamingServices | MovieId/SeriesId, StreamingServiceId | junction (M:N) |
| **MovieReviewSummaries** (ændring 07) | MovieId, Summary, Praise, Criticism, ReviewCount, Model, GeneratedAt | PK + FK Movies (1:1, ON DELETE CASCADE). AI-resumé af filmens anmeldelser |

MySQL-views: `MovieRatingOverview`, `SeriesRatingOverview`. Data kopieres ikke; tilsvarende MongoDB-views oprettes nedenfor.

---

## 2. MongoDB-collections

Migreringen er implementeret i `src/RottenPotatoes.Migrator` (`MongoMigrationService`, `Mappings/MongoMappings.cs`).
Dokumentklasserne ligger i `src/RottenPotatoes.Data/Mongo/` og deles med API'et (`Services/Mongo/`).
Id'er gemmes som int32, decimaler som Decimal128 og datoer som UTC.
**Migreret** markerer de beslutninger, migratoren har taget. Er I uenige, så ret både migratoren og dette dokument.

### movies

| Dokumentfelt | Type | MySQL-kilde |
|---|---|---|
| `_id` | int | Movies.Id |
| `title` | string | Movies.Title |
| `duration` | int | Movies.Duration |
| `releaseDate` | date | Movies.ReleaseDate |
| `resume` | string | Movies.Resume |
| `language` | string | Movies.Language |
| `ageRating` | string | Movies.AgeRating |
| `averageRating` | decimal | **Migreret:** beregnet som AVG(Ratings.Score), afrundet til 2 decimaler, så værdien er rigtig, også hvis ændring 05 (der udfylder Movies.AverageRating) ikke er kørt |
| `createdAt` | date | Movies.CreatedAt |
| `updatedAt` | date | Movies.UpdatedAt |
| `genres[]` {id, name} | embedded | MovieGenres ⋈ Genres |
| `actors[]` {id, name, dateOfBirth, biography} | embedded | MovieActors ⋈ Actors |
| `directors[]` {id, name, dateOfBirth, biography} | embedded | MovieDirectors ⋈ Directors |
| `awards[]` {id, name} | embedded | MovieAwards ⋈ Awards |
| `streamingServices[]` {id, name} | embedded | MovieStreamingServices ⋈ StreamingServices |
| `reviewSummary` {summary, praise, criticism, reviewCount, model, generatedAt} | embedded (valgfri) | MovieReviewSummaries (ændring 07). Udelades, hvis filmen ikke har et AI-resumé. Indlejret, da resuméet hører til én film og slettes med den |

### series

| Dokumentfelt | Type | MySQL-kilde |
|---|---|---|
| `_id` | int | Series.Id |
| `title`, `releaseDate`, `resume`, `language`, `ageRating` | | Series.Title, ReleaseDate, Resume, Language, AgeRating |
| `averageRating` | decimal | **Migreret:** beregnet som AVG(Ratings.Score), afrundet til 2 decimaler (samme værdi som `SeriesRatingOverview`). 0 hvis ingen ratings |
| `createdAt`, `updatedAt` | date | Series.CreatedAt, UpdatedAt |
| `genres[]` {id, name} | embedded | SeriesGenres ⋈ Genres |
| `actors[]` {id, name} | embedded | SeriesActors ⋈ Actors (DateOfBirth/Biography er ikke med, modsat movies) |
| `directors[]` {id, name} | embedded | SeriesDirectors ⋈ Directors |
| `awards[]` {id, name} | embedded | SeriesAwards ⋈ Awards |
| `streamingServices[]` {id, name} | embedded | SeriesStreamingServices ⋈ StreamingServices |
| `seasons` | int | Series.Seasons |
| `episodeCount` | int | Series.Episodes. Hedder `episodeCount`, så det er tydeligt, at feltet er et antal |

### ratings

| Dokumentfelt | Type | MySQL-kilde |
|---|---|---|
| `_id` | int | Ratings.Id |
| `userId` | int | Ratings.UserId (reference til users) |
| `target.type` | string | **Migreret:** `"movie"` når MovieId er sat, ellers `"series"` (CK_Ratings_ExactlyOneTarget) |
| `target.id` | int | Ratings.MovieId eller Ratings.SeriesId |
| `score` | decimal | Ratings.Score |
| `createdAt` | date | Ratings.CreatedAt |
| `review` {id, content, createdAt} | embedded (valgfri) | Reviews (Reviews.RatingId = Ratings.Id). **Migreret:** feltet udelades, hvis ratingen ikke har et review |
| | | **Ikke i design:** Ratings.UpdatedAt, Reviews.UpdatedAt |

### users

| Dokumentfelt | Type | MySQL-kilde |
|---|---|---|
| `_id` | int | Users.Id |
| `username` | string | Users.Username |
| `email` | string | Users.Email |
| `passwordHash` | string | Users.PasswordHash |
| `role` | string | Roles.Name via Users.RoleId (Mandatory 2). Denormaliseret som tekst, da en bruger har én rolle |
| `createdAt` | date | Users.CreatedAt |
| `updatedAt` | date | Users.UpdatedAt |

### userActivities

| Dokumentfelt | Type | MySQL-kilde |
|---|---|---|
| `_id` | int | UserActivity.Id / UserActivityArchive.Id |
| `userId` | int | UserId |
| `activityType` | string | ActivityType |
| `createdAt` | date | ActivityAt |
| `archivedAt` | date | **Migreret:** UserActivityArchive.ArchivedAt for arkiverede, `null` for aktive (UserActivity) |

`MongoUserActivityArchiver` i API'et markerer ikke-arkiveret aktivitet ældre end 90 dage med `archivedAt`.
Kører ved API-start og derefter dagligt kl. 01.00 UTC. Grænsen er streng (`createdAt < nu - 90 dage`),
og tidspunktet beregnes én gang pr. kørsel. Dokumenter slettes/flyttes ikke, og gamle arkivdatoer bevares.
Det erstatter MySQL-eventet `ArchiveOldUserActivity`; ingen lokal MongoDB-trigger eller Atlas-tjeneste kræves.
Hvert dokument opdateres atomisk med filter på `archivedAt: null` (matcher også manglende felt).
Hele kørslen er ikke én transaktion: ved delvise fejl fortsætter næste kørsel på de resterende dokumenter.
Fejl logges uden at stoppe API'et. Efter nedetid indhentes arkivering ved API-start.

### counters

Oprettes ikke af migratoren, men af API'et første gang, det opretter et dokument af den slags (`MongoIdGenerator`, `MongoCounter`).
MongoDB har ingen AUTO_INCREMENT, og `_id` er MySQL's heltals-id, så nye dokumenter får id fra en tæller.

| Dokumentfelt | Type | Indhold |
|---|---|---|
| `_id` | string | Tællerens navn: `users`, `movies`, `series`, `ratings`, `reviews` eller `userActivities` |
| `value` | int | Senest uddelte id. Startes ved det højeste eksisterende id (`reviews`: højeste `ratings.review.id`) og tælles op med `$inc` |

### Indexes

Migratoren opretter indexes, før data indsættes (som constraints i Neo4j):

| Index | Svarer til i MySQL |
|---|---|
| `users.username` (unik, kollation `en`/strength 1) | `UQ_Users_Username` (utf8mb4_0900_ai_ci) |
| `users.email` (unik, kollation `en`/strength 1) | `UQ_Users_Email` |
| `ratings { userId, target.type, target.id }` (unik) | `UQ_Ratings_User_Movie`, `UQ_Ratings_User_Series` |
| – (reviewet er ét indlejret felt pr. rating) | `UQ_Reviews_RatingId` |
| `ratings { target.type, target.id }` | `IX_Ratings_MovieId`, `IX_Ratings_SeriesId` (gennemsnit, top-film, sletning af en titels ratings) |
| `userActivities { archivedAt, createdAt }` | Finder ikke-arkiveret aktivitet ældre end 90 dage; intet TTL-index (arkivet bevares) |

**TODO:** Indexes til andre queries (fx `movies.title`, `movies.genres.id`).

På eksisterende MongoDB-data kan alle indexes oprettes med `make migrator TARGET=mongo-indexes`.
Kommandoen kan genkøres og sletter ikke dokumenter; eksisterende dubletter kan få et unikt index til at fejle.

### Views

`MongoRatingViews` opretter `movieRatingOverview` over `movies` og `seriesRatingOverview` over `series`.
De oprettes ved migrering eller separat med `make migrator TARGET=mongo-views`, som ikke sletter dokumenter.
Genkørsel opdaterer definitionerne; en almindelig collection med samme navn overskrives aldrig.

Begge views viser `_id` (filmens/seriens id), `title`, `averageRating` og `numberOfRatings`.
Et `$lookup` matcher `ratings.target.type` og `ratings.target.id` via target-indexet og beregner `$avg`/antal
inde i opslaget. Alle rating-dokumenter hentes derfor ikke ind i titel-dokumentet.
Titler uden ratings beholdes med gennemsnit 0 og antal 0. Ikke-negative gennemsnit afrundes til to decimaler
med +0.005 og `$trunc`, så halve værdier afrundes op ligesom MySQLs `DECIMAL(4,2)`.

Views er read-only, beregnes ved læsning og indeholder ingen kopi af data.
`MongoMovieService.GetTopRatedMoviesAsync` læser film-viewet, filtrerer på `numberOfRatings > 0`,
sorterer efter gennemsnit og derefter antal (begge faldende) og anvender limit.

---

## 3. Neo4j

Implementeret i `src/RottenPotatoes.Migrator` (`Neo4jMigrationService`, `Mappings/Neo4jMappings.cs`).
Community Edition har kun databasen `neo4j`, så migratoren skriver dertil. Designet blev oprindeligt lavet i en Enterprise-database (`rottenpotatoes`).

### Designbeslutninger

| Beslutning | Valg | Begrundelse |
|---|---|---|
| Entitet → node, kolonne → property | Ja | Standard-mapping fra relationel model til graf |
| Fremmednøgler og junction-tabeller | Bliver til edges og gemmes **ikke** som properties | Ellers ligger samme information to steder |
| Rating | Én `Rating`-node pr. brugers rating | Bevarer *hvem* der ratede *hvad*, så grafen kan svare på anbefalingsspørgsmål. Node frem for edge, fordi et review hører til en bestemt rating |
| Review | Egen node (`HAS_REVIEW`) | Egen identitet og egne tidsstempler. Giver plads til fx likes og kommentarer på reviews uden at ændre modellen |
| `averageRating` | Gemmes **ikke** | Beregnes i Cypher: `MATCH (m:Movie {id: $id})<-[:RATES]-(r:Rating) RETURN avg(r.score)`. Kan derfor ikke blive forældet |
| AI-resumé | Egen node `ReviewSummary` (`HAS_REVIEW_SUMMARY`) | Holder de lange tekster ude af `Movie`-noden. Højst ét pr. film: API'et skriver det med `MERGE`, mens filmen er låst, og sletter det sammen med filmen |
| User | `id`, `username`, `email`, `passwordHash`, `role` og normaliserede opslag | Eksisterende PBKDF2-hashes giver login uden MySQL. Hashes returneres ikke fra API'et. `role` er en property, da hver bruger har præcis én rolle |
| Lange tekster | `resume`, `biography` og `content` migreres | Komplet alternativ til MySQL. Neo4j gemmer lange strenge separat fra graf-strukturen |
| Retning | Subjekt → verbum → objekt | Fx "Actor ACTED_IN Movie". Neo4j kan følge edges lige hurtigt begge veje |
| Datatyper | Id → Integer, score → Float, datoer → `date`/`datetime` (UTC) | Neo4j har ingen decimal-type |

### Nodes

| Label | MySQL-kilde | Properties | Constraint |
|---|---|---|---|
| Movie | Movies | `id, title, duration, releaseDate, resume, language, ageRating` | `movie_id_unique` |
| Series | Series | `id, title, releaseDate, resume, language, ageRating, seasons, episodeCount` | `series_id_unique` |
| User | Users (+ Roles) | `id, username, usernameKey, email, emailKey, passwordHash, role` | `user_id_unique`, `user_username_key_unique`, `user_email_key_unique` |
| Actor | Actors | `id, name, dateOfBirth, biography` | `actor_id_unique` |
| Director | Directors | `id, name, dateOfBirth, biography` | `director_id_unique` |
| Genre | Genres | `id, name` | `genre_id_unique` |
| Award | Awards | `id, name` | `award_id_unique` |
| StreamingService | StreamingServices | `id, name` | `streaming_service_id_unique` |
| Rating | Ratings | `id, score, createdAt` | `rating_id_unique` |
| Review | Reviews | `id, content, createdAt` | `review_id_unique` |
| ReviewSummary | MovieReviewSummaries | `summary, praise, criticism, reviewCount, model, generatedAt` | – (findes via filmen) |
| UserActivity | UserActivity + UserActivityArchive | `id, activityType, createdAt, archivedAt` (kun arkiverede) | `user_activity_id_unique` |

Null-værdier gemmes ikke i Neo4j; propertyen findes så bare ikke på noden.

Neo4j bruger `IdSequence` med unikt `name` til film, serier, ratings, anmeldelser, brugere og brugeraktiviteter. Migratoren sætter
hver sekvens til mindst det højeste eksisterende id. Sekvensen og den nye node opdateres i samme
transaktion. `usernameKey` og `emailKey` foldes uden store/små bogstaver og accenter, så opslag og
unikhed bruger samme nøgler ved migrering, registrering og login.

Rating-ændringer låser den film eller serie, de tilhører, inden ejerskab og dubletter kontrolleres.
Sletning af en titel tager den samme lås før sletning af ratings og anmeldelser, så en samtidig
rating ikke efterlades uden titel. En rating, dens eventuelle anmeldelse og deres auditaktiviteter
gemmes i én transaktion.

`Neo4jUserActivityArchiver` i API'et erstatter MySQL-eventet `ArchiveOldUserActivity`: Den sætter `archivedAt`
på `UserActivity`-noder med `createdAt` ældre end 90 dage, ved API-start og dagligt kl. 01.00 UTC.
Noder slettes ikke. Indexet `user_activity_created_at` gør opslaget på `createdAt` hurtigt.

### Relationships

| MySQL-relation | Edge | Properties |
|---|---|---|
| MovieActors / SeriesActors | `(Actor)-[:ACTED_IN]->(Movie\|Series)` | – |
| MovieDirectors / SeriesDirectors | `(Director)-[:DIRECTED]->(Movie\|Series)` | – |
| MovieGenres / SeriesGenres | `(Movie\|Series)-[:IN_GENRE]->(Genre)` | – |
| MovieAwards / SeriesAwards | `(Movie\|Series)-[:WON]->(Award)` | – |
| MovieStreamingServices / SeriesStreamingServices | `(Movie\|Series)-[:AVAILABLE_ON]->(StreamingService)` | – |
| Ratings.UserId → Users | `(User)-[:GAVE]->(Rating)` | – |
| Ratings.MovieId / SeriesId → Movies / Series | `(Rating)-[:RATES]->(Movie\|Series)` | – |
| Reviews.RatingId → Ratings | `(Rating)-[:HAS_REVIEW]->(Review)` | – |
| MovieReviewSummaries.MovieId → Movies | `(Movie)-[:HAS_REVIEW_SUMMARY]->(ReviewSummary)` | – |
| UserActivity.UserId / UserActivityArchive.UserId → Users | `(User)-[:PERFORMED]->(UserActivity)` | – |

```mermaid
graph LR
  Actor -- ACTED_IN --> Movie
  Actor -- ACTED_IN --> Series
  Director -- DIRECTED --> Movie
  Director -- DIRECTED --> Series
  Movie -- IN_GENRE --> Genre
  Series -- IN_GENRE --> Genre
  Movie -- WON --> Award
  Series -- WON --> Award
  Movie -- AVAILABLE_ON --> StreamingService
  Series -- AVAILABLE_ON --> StreamingService
  User -- GAVE --> Rating
  Rating -- RATES --> Movie
  Rating -- RATES --> Series
  Rating -- HAS_REVIEW --> Review
  Movie -- HAS_REVIEW_SUMMARY --> ReviewSummary
  User -- PERFORMED --> UserActivity
```
