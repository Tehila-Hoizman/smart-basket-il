# Development Setup

Local setup notes for the development machine (Windows 10, PowerShell + Git Bash).
Project build and run instructions will be added in stage 1.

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

### Still to verify in stage 1
These tools are not tested yet behind the filter. Check each one when it is first used, and fix it
with a trust-store change, never by disabling checks:
- `dotnet restore` / NuGet (uses the Windows store; the revocation check behavior is unknown)
- Docker Desktop image pulls (needs the root in Docker's trust)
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
