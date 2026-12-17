# ADR 0005: Local database: PostgreSQL 18 + pgvector in WSL 2, a service container in CI

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** 1 (solution skeleton)
- **Related:** [dev-setup.md §4](../dev-setup.md#4-local-postgresql-in-wsl-2) (the exact commands)

## Context

The project needs PostgreSQL with two extensions, `vector` (pgvector) and `pg_trgm`, in three
places: on the development machine, in CI, and in production (Neon, stage 6). The original plan for
stage 1 was a `docker-compose.yml` with the `pgvector/pgvector` image.

Constraints on the development machine:
- **Windows 10 Pro, build 19045.** Current Docker Desktop no longer supports it: the installer exits
  with code 8. Upgrading Windows is out of scope.
- **Drive C: is nearly full** (0.3 GB free when checked). Drive D: has 133 GB free.
- **A native Windows PostgreSQL 19 runs as a service on port 5432**, for other work. It has
  `pg_trgm` but not `pgvector`, and it must not be touched.
- **WSL 2 is already installed** (WSL 3.0.5) with an Ubuntu 24.04 distro.
- **Only 8 GB of RAM**, shared with the IDE, a browser, .NET and Angular.

Versions available on 2026-12-17:
- Neon supports PostgreSQL 14–19, and **18 is its default**.
- The `pgvector/pgvector` image has tags for pg15–pg19 (pgvector 1.0.0).
- PostgreSQL 19 was released on 2026-11-19, one month earlier.

## Decision

1. **One major version everywhere: PostgreSQL 18.**
   - Local: `postgresql-18` 18.7 from the official PGDG apt repository.
   - CI: the image `pgvector/pgvector:pg18-trixie`.
   - Production: Neon with PostgreSQL 18.
2. **Locally, PostgreSQL runs in the existing WSL 2 Ubuntu distro:**
   - The distro's disk was moved from C: to **`D:\WSL\Ubuntu`**.
   - Packages: `postgresql-18` and `postgresql-18-pgvector` (1.0.0) from PGDG.
   - **systemd** is enabled in the distro, so Postgres starts when the distro starts.
   - The cluster listens on **`127.0.0.1:5433`**, so the Windows PG 19 on 5432 is not affected.
   - WSL **localhost forwarding** makes it reachable from Windows. Connection strings use
     `Host=127.0.0.1`, not `localhost`, because only IPv4 is forwarded.
   - **`instanceIdleTimeout=-1`** keeps the distro running when no WSL window is open. The default
     (15 s) stopped Postgres in the middle of a `psql` password prompt.
   - **`memory=2GB`** caps the WSL VM.
3. **Roles and databases:**
   - The app role `smartbasket` can log in with a password (`scram-sha-256`). It is not a superuser
     and cannot create databases or roles.
   - It owns two databases: **`smartbasket_dev`** and **`smartbasket_test`**.
   - The extensions `vector` and `pg_trgm` are created in both by the `postgres` superuser.
     `vector` is not a trusted extension, so the app role cannot create it. EF migrations still run
     `CREATE EXTENSION IF NOT EXISTS`. That is a no-op locally, and it does the work in CI (where the
     user is a superuser) and on Neon.
4. **Integration tests** run against the database named in the connection string: locally the
   dedicated `smartbasket_test` database in WSL, and in CI a `pgvector/pgvector:pg18-trixie` service
   container. Testcontainers is not used.
5. **Secrets:** the password is set by the developer at the prompt and goes only into User Secrets /
   environment variables, never into git.

## Alternatives considered

| Alternative | Why not chosen |
|---|---|
| **Docker Desktop + `docker-compose`** (the original plan) | Not possible: current Docker Desktop does not install on Windows 10 build 19045 (installer exit code 8), and upgrading Windows is out of scope. |
| **Docker Engine inside WSL** (no Docker Desktop) | Would keep `docker-compose`, but adds a second runtime and image pulls to maintain, for one container. Installing Postgres in WSL directly is simpler, and CI still uses the official image. |
| **pgvector on the native Windows PostgreSQL 19** | pgvector would have to be built with the MSVC C++ tools. It would also be a different major version from CI and Neon, and the shared service is used for other work. |
| **A Neon dev branch as the local database** | Needs the network for every test run, is slower, and uses the free tier's 1 GB. |
| **Testcontainers for integration tests** | Needs a Docker engine on the machine. |
| **PostgreSQL 19** | Released a month ago, and not Neon's default. 18 is the newest version that is the default everywhere. |
| **A finite `instanceIdleTimeout`** (e.g. 2 h) or "keep a WSL window open" | The docs do not define what counts as idle, so the distro could still stop mid-session. A window that must stay open is easy to forget, and the failure ("connection refused") is unclear. |

## Trade-offs

- **Local and CI are installed differently** (apt packages vs. a Docker image). Both are PostgreSQL
  18 with pgvector 1.0.0 today, but the minor and pgvector versions are not pinned, so they can drift.
  Acceptable for a learning project: CI catches a difference before production does.
- **The setup is manual.** A reviewer cannot run one `docker compose up`. Every command is
  documented in [dev-setup.md §4](../dev-setup.md#4-local-postgresql-in-wsl-2), so it can be
  repeated.
- **Tests share one database** instead of getting a fresh container per run. Each test run must
  bring the schema up to date and clean up its own data. The exact strategy is decided when the
  test project is written.
- **Global WSL settings changed** (`localhostForwarding`, `instanceIdleTimeout`, `memory`). They
  apply to every distro on the machine. There is only one today. The old values and how to revert
  are in dev-setup.md.
- **The distro stays up until stopped**, holding up to 2 GB of RAM. Stop it with
  `wsl --terminate Ubuntu` when not working on the project. After a Windows reboot, start it once
  with `wsl -d Ubuntu --exec true`.
- **The collation is `C.UTF-8`.** Hebrew is stored correctly, but `ORDER BY` on text sorts by code
  point, not in Hebrew dictionary order. Matching uses `pg_trgm` and vectors, so this does not
  matter now. A per-column ICU collation can be added if it ever does.
- **Docs vs. reality:** Microsoft's docs mark `[boot] systemd` as Windows 11 only, but it works here
  with the Store version of WSL (3.0.5). If a WSL update breaks it, the fallback is to start the
  cluster by hand with `sudo pg_ctlcluster 18 main start`.
