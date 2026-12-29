# Isolated PostgreSQL and pgvector acceptance on Windows

The core Unity package does not depend on PostgreSQL. The optional vector service requires an actual database with the `vector` extension preinstalled; it never grants itself extension-installation privileges. These utilities validate that dependency without changing an existing PostgreSQL installation or service.

Prerequisites: Windows x64 PostgreSQL with its development headers and `postgres.lib`, Visual Studio C++ x64 build tools, and an authorized upstream pgvector checkout. The inspected setup was PostgreSQL 18.6 and pgvector v1.0.0 (`5ffa949c3f286ec8fe3b37ec4c17dd24d2522afc`). Review their upstream licenses before redistribution. These scripts do not distribute database binaries.

```powershell
git clone --branch v1.0.0 --depth 1 https://github.com/pgvector/pgvector.git .local-validation/pgvector
& Services/PgvectorValidation/setup_isolated_pgvector.ps1 -InstalledPostgresRoot 'C:/Program Files/PostgreSQL/18' -Destination .local-validation/postgres -PgvectorSource .local-validation/pgvector -VisualStudioVcVars 'C:/Program Files (x86)/Microsoft Visual Studio/2022/BuildTools/VC/Auxiliary/Build/vcvars64.bat'
& Services/.venv-vector/Scripts/python.exe Services/PgvectorValidation/live_pgvector_acceptance.py --repository . --postgres-root .local-validation/postgres --data-dir ReleaseValidation/current/evidence/pgvector-run-001/postgres-data --output ReleaseValidation/current/evidence/pgvector-run-001 --port 55432
```

The setup copies `bin`, `lib`, `include` and `share` into a new empty destination and builds the extension there. It records the source commit and installed extension checksum. It refuses existing nonempty destinations. The validation script reads the isolated installation and its ownership record, but creates its new PostgreSQL data directory, temporary password and evidence only under a fresh repository validation output directory. It binds only loopback, runs all four real vector engine lifecycle/filter/authorization tests, exercises 20 concurrent upserts and queries, observes a stopped-database failure and verifies all records after restart. It stops only its owned cluster and deletes its temporary password file. A later independent run needs a new output directory; it never deletes previous data.

Keep isolated installations, data, model assets and environments out of source/release bundles. Use `ReleaseValidation/current/` or another ignored local directory. Passing these checks establishes Python service/database behavior; Unity provider end-to-end acceptance, production database authorization, sustained workload limits and deployment operations remain separate release gates. No physical-device or production-readiness claim follows from this utility.

Upstream references: [pgvector installation](https://github.com/pgvector/pgvector#installation), [PostgreSQL initdb](https://www.postgresql.org/docs/18/app-initdb.html).
