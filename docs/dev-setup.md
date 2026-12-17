# Development Setup

Local setup notes for the development machine (Windows 10, PowerShell + Git Bash).
The short build, test and run instructions are in the [README](../README.md#local-setup); this file
has the machine-specific details behind them.

Contents:
1. Working behind a TLS-intercepting filter (Netspark)
2. GitHub sign-in with GitHub CLI
3. Rule: never disable certificate checks
4. Local PostgreSQL in WSL 2 ([ADR 0005](adr/0005-local-database-setup.md))

---

## 1. Working behind a TLS-intercepting filter (Netspark)

### The problem
The development network goes through **Netspark**, an Israeli content-filtering service. It
intercepts HTTPS and re-signs every site's certificate with its own root CA. GitHub's chain as
seen from this machine:

```
github.com  ←  Netspark R184  ←  Netspark RIM (root, self-signed)
```

The Netspark root is installed in the **Windows certificate store** (CurrentUser\Root and
LocalMachine\Root), so browsers work. Tools that bring their own trust store, or that insist on a
revocation check, fail:

| Tool | Trust store | Symptom |
|---|---|---|
| Git (OpenSSL backend), Git Bash `curl` | Git's own `ca-bundle.crt` | `SSL certificate problem: self signed certificate in certificate chain` |
| Git (schannel backend), Windows `curl.exe`, Git Credential Manager | Windows store + revocation check | `CRYPT_E_NO_REVOCATION_CHECK (0x80092012)`: the revocation servers can't be reached |
| Node.js / npm | Node's built-in CA list | Certificate errors unless `NODE_EXTRA_CA_CERTS` is set |

The fix is to **add the Netspark root to each tool's trust store**. Never turn verification off
(see section 3).

### Step 1: Export the Netspark root from the Windows store
PowerShell:
```powershell
New-Item -ItemType Directory -Force C:\certs | Out-Null
$c = Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -like '*OU=Netspark RIM*' | Select-Object -First 1
"-----BEGIN CERTIFICATE-----`n" + [Convert]::ToBase64String($c.RawData, 'InsertLineBreaks') + "`n-----END CERTIFICATE-----" |
  Set-Content -Encoding ascii C:\certs\netspark-root.pem
```
Expected identity (check it before trusting the file):
- Subject: `CN=www.netspark.com, OU=Netspark RIM, O=Netspark`
- SHA-1 thumbprint: `1ECF5FF1ECB66B611F7ECADAB6EA979C02E224C6`
- Valid until: 2036-07-09

```bash
openssl x509 -in /c/certs/netspark-root.pem -noout -subject -fingerprint -sha1 -enddate
```

### Step 2: Git, using a merged CA bundle
Create a copy of Git's bundle with the Netspark root appended. Git's own file is **not modified**.
```powershell
Get-Content "C:\Program Files\Git\mingw64\ssl\certs\ca-bundle.crt", C:\certs\netspark-root.pem |
  Set-Content -Encoding ascii C:\certs\ca-bundle-with-netspark.crt
```
Point Git at it (global config, so all repos for this user):
```bash
git config --global http.sslBackend openssl
git config --global http.sslCAInfo C:/certs/ca-bundle-with-netspark.crt
```
Why OpenSSL rather than schannel: schannel already trusts Netspark, but it fails on the revocation
check. The only way to make schannel pass would be to disable that check, which is forbidden.
OpenSSL with an explicit bundle keeps full chain verification.

Verify:
```bash
git config --show-origin --get-regexp '^http\.'   # sslbackend=openssl, sslcainfo=C:/certs/...
git config --get http.sslVerify                    # must print nothing (default: true)
grep -c 'BEGIN CERT' /c/certs/ca-bundle-with-netspark.crt   # Git's count + 1
git ls-remote https://github.com/Tehila-Hoizman/smart-basket-il.git
```

> **Maintenance:** the merged bundle is a copy. After a Git for Windows update (which may refresh
> Git's CA list), or if Netspark rotates its root, re-run step 2.

### Step 3: Node.js / npm / Angular CLI
Node adds the certificates in this file to its built-in list:
```powershell
[Environment]::SetEnvironmentVariable('NODE_EXTRA_CA_CERTS', 'C:\certs\netspark-root.pem', 'User')
```
Open a **new** terminal for it to take effect.

> **Second interceptor on this machine: ESET.** The Windows store also has the
> **ESET SSL Filter CA** (antivirus HTTPS scanning, thumbprint `EC0EC405…4D95`, exported at
> `C:\Users\sh\corp-ca.pem`). On 2026-12-17, a process started before the change
> (the Claude Code session) still had `NODE_EXTRA_CA_CERTS=C:\Users\sh\corp-ca.pem`, from an
> unknown earlier setup. The user-level value is now the Netspark root. Check with
> `echo $env:NODE_EXTRA_CA_CERTS` in a new terminal. `NODE_EXTRA_CA_CERTS` accepts **one file**, so if both filters ever intercept
> Node traffic, put both certificates into one PEM file and point the variable at that file.

### Other tools behind the filter
Check each tool when it is first used, and fix it with a trust-store change, never by disabling
checks:
- `dotnet restore` / NuGet, `dotnet tool install`, `dotnet package search`: **checked 2026-12-17,
  they work** with no changes (they use the Windows store).
- `gh` (GitHub CLI) API calls: work, but on 2026-12-17 one call failed with `HTTP 401` after a
  failed token refresh (`HTTP 500`), and worked again a few minutes later. If it persists:
  `gh auth login`.
- ~~Docker Desktop image pulls~~: not applicable. Docker Desktop does not install on this
  Windows build, so local Postgres runs in WSL instead (section 4).
- WSL 2 (Ubuntu): **checked 2026-12-17, not intercepted.** From inside WSL, `apt.postgresql.org`,
  `archive.ubuntu.com` and `github.com` show their real issuers (Let's Encrypt, Sectigo), so the
  Netspark root is **not** added to Ubuntu's trust store (section 4.4).
- Npgsql → Neon (TLS on port 5432; may or may not be intercepted)
- The Gemini API from .NET `HttpClient`

---

## 2. GitHub sign-in with GitHub CLI

**Git Credential Manager fails behind Netspark** ("Logon failed"). It makes its own HTTPS calls
through the Windows store, so it most likely runs into the same revocation-check error. Instead, sign in with
**GitHub CLI** and use it as Git's credential helper for github.com:
```bash
gh auth login        # GitHub.com → HTTPS → log in with a web browser
gh auth setup-git    # makes gh the credential helper for https://github.com
gh auth status
```
This adds to `~/.gitconfig`:
```
[credential "https://github.com"]
    helper =
    helper = !'C:\Program Files\GitHub CLI\gh.exe' auth git-credential
```
The empty `helper =` line clears the global `manager` helper for github.com only, so GCM is still
used for other hosts.

The commit identity for this repo is set locally to the account's noreply address, so the
personal email stays out of public history:
```bash
git config user.email "158567951+Tehila-Hoizman@users.noreply.github.com"
```

---

## 3. Rule: never disable certificate checks

Not in code, scripts, CI or tool config. Specifically, **never**:
- return `true` from `ServerCertificateCustomValidationCallback` / `RemoteCertificateValidationCallback`
- use `HttpClientHandler.DangerousAcceptAnyServerCertificateValidator`
- set `git config http.sslVerify false`, `GIT_SSL_NO_VERIFY=1` or `http.schannelCheckRevoke false`
- use `curl -k` / `--insecure` / `--ssl-no-revoke`, or `NODE_TLS_REJECT_UNAUTHORIZED=0`, or `npm config set strict-ssl false`

If a tool fails on a certificate, **fix the trust store** (sections 1–2) or the network.
`--ssl-no-revoke` was used exactly once, by hand, to diagnose the problem
([data-sources.md §2.14](data-sources.md)).

The Worker in production (GitHub Actions) and the API host run outside this network, so none of
this setup applies there. Their builds must work with default certificate validation.

---

## 4. Local PostgreSQL in WSL 2

Why WSL and not Docker: see [ADR 0005](adr/0005-local-database-setup.md). In short, Docker Desktop
does not install on Windows 10 build 19045, and C: has almost no free space.

**Result:** PostgreSQL **18.7** with **pgvector 1.0.0** and **pg_trgm 1.6**, in the Ubuntu 24.04
WSL distro, reachable from Windows at **`127.0.0.1:5433`**. The native Windows PostgreSQL 19 service
on port 5432 is a separate server and is not touched.

| | Value |
|---|---|
| Host / port | `127.0.0.1` / `5433` (use `127.0.0.1`, not `localhost`: see 4.6) |
| App role | `smartbasket` (login, password, not a superuser) |
| Databases | `smartbasket_dev`, `smartbasket_test` (owner `smartbasket`, UTF8, `C.UTF-8`) |
| Extensions in both | `vector`, `pg_trgm` (created by `postgres`) |
| Distro disk | `D:\WSL\Ubuntu\ext4.vhdx` |

### 4.1 Daily use

| Task | Command (PowerShell) |
|---|---|
| Start, after a Windows reboot (once per session) | `wsl -d Ubuntu --exec true` |
| Is it running? | `wsl -l --running` and `Test-NetConnection 127.0.0.1 -Port 5433 -InformationLevel Quiet` |
| Stop, to free the RAM | `wsl --terminate Ubuntu` |
| Connect with `psql` | `& "C:\Program Files\PostgreSQL\19\bin\psql.exe" -h 127.0.0.1 -p 5433 -U smartbasket -d smartbasket_dev` |
| Server log | `wsl -d Ubuntu -u root -- tail -50 /var/log/postgresql/postgresql-18-main.log` |

The start command returns at once. systemd starts Postgres, and the distro then stays up until it
is stopped (4.5).

### 4.2 Move the distro's disk from C: to D:
C: had 0.3 GB free and the distro's `ext4.vhdx` (1.5 GB) was on C:, under
`%LOCALAPPDATA%\wsl\{…}`. Every `apt install` would have grown it on C:.
```powershell
wsl --shutdown
New-Item -ItemType Directory -Force D:\WSL\backup, D:\WSL\Ubuntu | Out-Null
wsl --export Ubuntu D:\WSL\backup\ubuntu-2026-12-17.tar      # safety copy
wsl --manage Ubuntu --move D:\WSL\Ubuntu
Get-ChildItem HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss | % { (Get-ItemProperty $_.PSPath).BasePath }   # D:\WSL\Ubuntu
```
- The first `--move` failed with `ERROR_SHARING_VIOLATION`, because the WSL service still held the
  disk right after the export. Running `wsl --shutdown` again and waiting ~10 s fixed it.
- The backup `.tar` can be deleted once everything works. To restore from it, run
  `wsl --unregister Ubuntu` (this **deletes** the current distro), then
  `wsl --import Ubuntu D:\WSL\Ubuntu D:\WSL\backup\ubuntu-2026-12-17.tar`.

### 4.3 WSL settings changed on this machine

**`C:\Users\sh\.wslconfig`** (global: applies to every WSL 2 distro):
```ini
[wsl2]
localhostForwarding=true
memory=2GB

[general]
instanceIdleTimeout=-1
```

| Setting | Before (2026-12-17) | Now | Why |
|---|---|---|---|
| `localhostForwarding` | **`false`** (reason unknown) | `true` | Windows reaches the WSL server on `127.0.0.1:5433`. |
| `memory` | not set (default: 50% of RAM, 4 GB) | `2GB` | 8 GB of RAM shared with the IDE, browser, .NET and Angular. Raise it if Postgres or WSL becomes slow. |
| `instanceIdleTimeout` | not set (default: 15000 ms) | `-1` | See 4.5. |

**`/etc/wsl.conf`** inside Ubuntu (original saved as `/etc/wsl.conf.bak-2026-12-17`):
```ini
[network]

[boot]
systemd=true
```
The empty `[network]` section was already there. `[boot] systemd=true` was added, so Postgres runs
as a normal systemd service and starts with the distro. Microsoft's docs mark `[boot]` as
Windows 11 only, but it works here with WSL 3.0.5 from the Microsoft Store.

Every change needs `wsl --shutdown` to take effect.

**To revert:**
- `.wslconfig`: set `localhostForwarding=false`, delete the `memory=` line and/or the `[general]`
  section, then `wsl --shutdown`.
- `wsl.conf`: `wsl -d Ubuntu -u root -- cp -p /etc/wsl.conf.bak-2026-12-17 /etc/wsl.conf`, then
  `wsl --shutdown`. Without systemd, start Postgres by hand with
  `wsl -d Ubuntu -u root -- pg_ctlcluster 18 main start`.

### 4.4 Install PostgreSQL 18 + pgvector
Run as root in the distro (`wsl -d Ubuntu -u root`), so no sudo password is needed:
```bash
export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y postgresql-common ca-certificates
/usr/share/postgresql-common/pgdg/apt.postgresql.org.sh -y   # adds /etc/apt/sources.list.d/pgdg.sources
apt-cache policy postgresql-18-pgvector                       # check it exists before installing
apt-get install -y postgresql-18 postgresql-18-pgvector
pg_conftool 18 main set port 5433
systemctl restart postgresql@18-main
pg_lsclusters                                                 # 18 main 5433 online
```
- The package creates the cluster `18/main` and starts it on 5432. It is moved to 5433 because
  Windows' `localhost:5432` belongs to the Windows PG 19 service.
- `listen_addresses` is left at its default, `localhost`, so the server is not reachable from the
  network. `pg_hba.conf` requires `scram-sha-256` for TCP connections.
- `pg_trgm` is part of `postgresql-18` (contrib); only pgvector needs its own package.

**No Netspark certificate inside WSL.** On 2026-12-17, HTTPS from WSL was **not** intercepted:
`apt.postgresql.org` and `archive.ubuntu.com` showed Let's Encrypt and `github.com` showed Sectigo,
while the same hosts from Windows showed `Netspark R184`. So the Netspark root is not added to
Ubuntu's trust store: an unnecessary root CA only widens what is trusted. **If `apt` ever fails with
a certificate error**, check the issuer first:
```bash
echo | openssl s_client -connect apt.postgresql.org:443 -servername apt.postgresql.org 2>/dev/null | openssl x509 -noout -issuer
```
If it is Netspark, verify the file (SHA-1 `1ECF5FF1…E224C6`, see section 1, step 1) and trust it:
```bash
openssl x509 -in /mnt/c/certs/netspark-root.pem -noout -subject -fingerprint -sha1 -enddate
cp /mnt/c/certs/netspark-root.pem /usr/local/share/ca-certificates/netspark-root.crt
update-ca-certificates
```

### 4.5 Keeping the distro running
By default, WSL stops a distro **15 seconds** after the last process started from Windows exits.
systemd services do not count. Before the change, `psql` reached the password prompt and then got
`Connection refused`: the distro had stopped while the password was being typed, and `psql` opens
a new connection after the prompt.

`instanceIdleTimeout=-1` (in `[general]`) turns that off. `vmIdleTimeout` would not help: it
controls the VM, which only stops after its distros. The cost is that the distro holds up to 2 GB of
RAM until `wsl --terminate Ubuntu` or a reboot.

Verified: after `wsl -d Ubuntu --exec true`, Ubuntu was still running 30 s later with no WSL window
open, and `psql` from Windows connected.

### 4.6 Role, databases and extensions
The role is created by the developer, because it prompts for the password. Never put the password
in a file or a chat:
```powershell
wsl -d Ubuntu -u postgres -- createuser -p 5433 --pwprompt smartbasket
```
Then, as `postgres` (`wsl -d Ubuntu -u postgres`):
```bash
for db in smartbasket_dev smartbasket_test; do
  createdb -p 5433 -O smartbasket "$db"
  psql -p 5433 -d "$db" -c 'CREATE EXTENSION IF NOT EXISTS vector; CREATE EXTENSION IF NOT EXISTS pg_trgm;'
done
```
- `vector` is not a trusted extension, so only a superuser can create it. That's why it is created
  here and not by the app role. EF migrations still say `CREATE EXTENSION IF NOT EXISTS`: a no-op
  here, and needed in CI and on Neon.
- Since PostgreSQL 15 the `public` schema belongs to the database owner, so `smartbasket` can create
  tables without extra grants.

Check from Windows (prompts for the password):
```powershell
& "C:\Program Files\PostgreSQL\19\bin\psql.exe" -h 127.0.0.1 -p 5433 -U smartbasket -d smartbasket_dev -c "select version();" -c "select extname, extversion from pg_extension order by 1;"
```
Expected: `PostgreSQL 18.7 (Ubuntu 18.7-1.pgdg24.04+5)`, then `pg_trgm 1.6`, `plpgsql 1.0`,
`vector 1.0.0`.

**Why `127.0.0.1` and not `localhost`:** Postgres in WSL listens on IPv4 only, so the relay forwards
only `127.0.0.1:5433`. A client that resolves `localhost` tries `::1` first, fails, then falls back
to IPv4, which adds a delay to every new connection.

### 4.7 Connection strings
Stored in **User Secrets**, never in `appsettings*.json` or git. Each project has a `UserSecretsId`
in its `.csproj`; the values live in `%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`,
**unencrypted**, outside the repo.

| Project | Key | Database |
|---|---|---|
| `src/Api` | `ConnectionStrings:SmartBasket` | `smartbasket_dev` |
| `src/Worker` | `ConnectionStrings:SmartBasket` | `smartbasket_dev` |
| `tests/IntegrationTests` | `ConnectionStrings:SmartBasketTest` | `smartbasket_test` |

Set them from the repo root, in PowerShell. The password is read without echo; PowerShell's
history file records only the variable names, never the value:
```powershell
$pw = Read-Host -AsSecureString "smartbasket password"
$plain = [Net.NetworkCredential]::new('', $pw).Password
$dev  = "Host=127.0.0.1;Port=5433;Database=smartbasket_dev;Username=smartbasket;Password=$plain"
$test = "Host=127.0.0.1;Port=5433;Database=smartbasket_test;Username=smartbasket;Password=$plain"
dotnet user-secrets set "ConnectionStrings:SmartBasket"     $dev  --project src/Api
dotnet user-secrets set "ConnectionStrings:SmartBasket"     $dev  --project src/Worker
dotnet user-secrets set "ConnectionStrings:SmartBasketTest" $test --project tests/IntegrationTests
Remove-Variable pw, plain, dev, test
```
If the password contains `;` or `'`, it needs quoting inside the connection string.

Where they are read:
- **Api and Worker:** User Secrets load only in the `Development` environment. `dotnet run` sets
  it through `Properties/launchSettings.json`, and `dotnet ef` uses it by default.
- **Integration tests:** the fixture reads the project's User Secrets, then environment variables.
  CI sets `ConnectionStrings__SmartBasketTest`. The tests **refuse to run** unless the database
  name ends in `_test`, and they run the API host in a `Testing` environment, so the API's own
  secrets (the dev database) never load during tests.

### 4.8 Migrations and tests
```powershell
dotnet tool restore                                   # dotnet-ef 11.0.1, pinned in dotnet-tools.json
dotnet ef database update --project src/Infrastructure --startup-project src/Api   # dev database
dotnet ef migrations script --project src/Infrastructure --startup-project src/Api # review SQL, offline
dotnet test                                           # migrates smartbasket_test itself, then runs
```
- **Adding a migration:** `dotnet ef migrations add <Name> --project src/Infrastructure
  --startup-project src/Api --output-dir Persistence/Migrations`. Review its SQL with
  `migrations script` before applying it. CI fails if the model changes without a migration.
- **Generating or scripting a migration needs no database:** EF's design-time tools are allowed to
  run without a connection string ([ADR 0004](adr/0004-schema-management.md)).
- **The tests leave no data behind:** each database test runs in a transaction that is never
  committed.
- **`dotnet test` uses Microsoft.Testing.Platform** (opted in via `global.json`). The .NET 11 SDK
  no longer runs xUnit v3 through the old VSTest runner.
