# Prompt: build the WISEflow ZIP without secrets

Paste the text below to an agent working in this repository.

---

Build the hand-in ZIP for the final project (Databases for Developers, Rotten Potatoes) from this repository. Each group member uploads it individually to WISEflow together with the report PDF.

## What the assignment asks for

The requirements are in `docs/opgave/Final project description.pdf`, section "Final Project Delivery". Read it first. The artifacts are:

- Relational database scripts: creation (tables, keys, indexes, constraints), test data, stored procedures, triggers, views, events, users and privileges.
- MongoDB: a dump file of the document database and the script that loads the test data.
- Neo4j: a dump file of the graph database and the script that loads the test data.
- Source code of the CRUD application and of the migrator (also as a link to the public repo `https://github.com/Nuggitt/RottenPotatoes`).
- A README with a setup guide that gets all three databases running locally.

## What to put in the ZIP

Name the file `RottenPotatoes-Final-Code-and-SQL.zip`, with one top-level folder `RottenPotatoes/`. Write it to `backups/` (ignored by Git), not to the repository root.

Include:

- `src/`, `tests/`, `RottenPotatoes.sln`, `Directory.Build.props`, `global.json`, `.editorconfig`
- `database/` (MySQL dump in `database/mysql/init/`, the numbered scripts in `database/mysql/changes/`, the scripts in `database/mysql/security/`, and the MongoDB and Neo4j design and load files)
- `compose.yaml`, `Dockerfile.dev`, `Makefile`, `README.md`
- `.env.example` and `.env.cloud.example`
- `postman/`
- `docs/`, except the files listed under "Leave out"

Before building, check that a MongoDB dump and a Neo4j dump exist in the repository. The README section "Alternativ: indlæs MongoDB og Neo4j fra dumps" says where they are expected. If either is missing, stop and tell the user. Do not create the dumps or run the migrator without asking.

The MySQL dump is stored in Git LFS. Check that the file in the working tree is the real dump (tens of megabytes) and not a small LFS pointer file.

## Leave out

- `.env`, `.env.cloud` and any other file with real passwords, tokens or connection strings
- `.git/`, `.github/`, `.DS_Store`, `.vs/`, `.idea/`, `.vscode/`
- `bin/`, `obj/`, `.container-build/`, `TestResults/`
- `backups/`
- Report drafts and working files: `docs/report/Final-report.docx`, `docs/report/final-diagrams.html`, `docs/report/final/`, `docs/report/Mandatory2-report-sections.docx`
- This prompt file

Build the ZIP from an explicit include list, not by zipping the folder and excluding afterwards.

## Check for secrets before you finish

1. List the contents of the finished ZIP and confirm that none of the left-out paths are in it.
2. Search the files in the ZIP for the values of every variable in `.env` and `.env.cloud`. Compare the values without printing them. Report only the file name and variable name of any hit.
3. Search for connection-string patterns: `mongodb+srv://`, `neo4j+s://` followed by credentials, `Password=`, `Pwd=`, `AccountKey=`, and JWT-looking strings.
4. `README.md` (section 14, cloud deployment) and `docs/cloud-deployment.md` show the password of the demo admin account. The user decided to keep the repository files as they are. Tell the user that these two files are in the ZIP with that password, and ask whether to include them unchanged. Do not edit them yourself.

Never print a password, token or connection string in your output.

## Test the ZIP

Unzip it to a temporary folder outside the repository and follow appendix 10.1 of the report from that folder:

1. `cp .env.example .env` and fill in test passwords and a `JWT_SECRET`.
2. `make up`, then `make db-users`, then `make db-apply` for each numbered script in `database/mysql/changes/`, in order.
3. `make db-status`, `make build`, `make api`, and open Swagger.
4. Load MongoDB and Neo4j from the dumps, as the README describes.

Use a separate Docker Compose project name so the test does not touch the user's existing containers and volumes. Remove the test containers, volumes and the temporary folder afterwards.

If Docker hangs, the cause is usually OrbStack, not the Docker CLI.

## Do not

- Change cloud resources, firewall rules, credentials, app settings or role assignments.
- Re-run the cloud import, the cloud migration or the deployment.
- Commit, push or change Git history.
- Change the stored-procedure or transaction design.

## Report back

- The path and size of the ZIP and the number of files in it.
- The result of each secret check (hits by file and variable name only).
- Which test steps you ran and whether each passed.
- Anything the assignment asks for that is missing from the ZIP.
- Whether appendix 10.1 and 10.2 of the report still match the ZIP. They currently name `RottenPotatoes-Mandatory2-Code-and-SQL.zip` and "the four numbered scripts", while the repository has seven change scripts.
