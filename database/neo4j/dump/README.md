# Neo4j-dump

`neo4j.dump` er databasen `neo4j` lavet med `neo4j-admin database dump` (Neo4j 2026.10 Community).
Den er migreret fra MySQL-dumpet (`rotten_potatoes_full_dump.sql` + ændringsscripts 01-07) med migratoren:

| Label | Noder |
|---|---|
| `Movie` / `Series` | 5.000 / 1.000 |
| `User` | 20.001 |
| `Rating` / `Review` | 500.000 / 200.000 |
| `Actor` / `Director` | 40.246 / 2.553 |
| `Genre` / `Award` / `StreamingService` | 290 / 5 / 7 |
| `UserActivity` | 1 |

Med i dumpet: relationer, constraints, indexes og `IdSequence`-noderne til nye id'er.
Ikke med: Neo4j-login. Brugeren `neo4j` har stadig passwordet fra `NEO4J_PASSWORD` i `.env`.

Filen ligger i Git LFS (se README, afsnit 2). Community Edition kan kun dumpe og indlæse en stoppet
database, så kommandoerne stopper Neo4j kortvarigt.

```bash
make neo4j-load CONFIRM=yes   # erstatter databasen neo4j med dumpet
make neo4j-dump               # laver et nyt dump af den lokale database
```

Til Neo4j AuraDB: upload filen under *Import database* i Aura-konsollen.
