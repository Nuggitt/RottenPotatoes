# MySQL-dump

`rotten_potatoes_full_dump.sql` er dumpet fra Mandatory 1 (ca. 96 MB). Det ligger i Git LFS
(se README, afsnit 2). Andre `*.sql` i denne mappe er git-ignoreret.

- **Ny database:** MySQL-containeren importerer automatisk alle `*.sql` herfra, men kun første gang, når volumen `rotten-potatoes_mysql-data` er tom.
- **Eksisterende database:** `make db-import DUMP=database/mysql/init/rotten_potatoes_full_dump.sql`

Læg kun ét fuldt dump her. De opdelte scripts (`01_schema.sql` … `07_events.sql`) indeholder de samme objekter.
