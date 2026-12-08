# MongoDB-dump

`rotten_potatoes.archive.gz` er databasen `RottenPotatoes` lavet med `mongodump --gzip --archive`.
Den er migreret fra MySQL-dumpet (`rotten_potatoes_full_dump.sql` + ændringsscripts 01-07) med migratoren:

| Collection | Dokumenter |
|---|---|
| `movies` | 5.000 |
| `series` | 1.000 |
| `users` | 20.001 |
| `ratings` | 500.000 (200.000 med indlejret review) |
| `userActivities` | 1 |

Med i dumpet: indexes og views (`movieRatingOverview`, `seriesRatingOverview`).
Ikke med: MongoDB-konti. De oprettes med `make mongo-users`.

Filen ligger i Git LFS (se README, afsnit 2).

```bash
make mongo-load CONFIRM=yes   # sletter databasen og indlæser dumpet
make mongo-users              # konti til API og migrator
make mongo-dump               # laver et nyt dump af den lokale database
```

Til MongoDB Atlas: `mongorestore --uri "<atlas-uri>" --gzip --archive=rotten_potatoes.archive.gz`.
