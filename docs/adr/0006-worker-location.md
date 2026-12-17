# ADR 0006: The Worker runs in Israel, on one host for all chains

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** 2 (data pipeline)
- **Related:** [ADR 0005](0005-local-database-setup.md) (WSL setup), [data-sources.md §2.14–2.15](../data-sources.md) (probe results)

## Context

The original plan scheduled the ingestion Worker in GitHub Actions. GitHub-hosted runners run
outside Israel, so the first task of stage 2 was a download probe from a runner
([`portal-probe.yml`](../../.github/workflows/portal-probe.yml), three runs on 2026-12-17):

| Portal | From GitHub Actions (outside Israel) | From Israel (WSL on the dev machine) |
|---|---|---|
| Shufersal | ✅ Reachable (hosted on Azure North Europe) | ✅ |
| Carrefour | ❌ **Blocked**: DNS resolves, but TCP 443 gets no reply (packets dropped) | ✅ |
| Cerberus (Rami Levy) | ✅ Reachable in runs 2 and 3; one transient DNS failure in run 1 | ✅ |

Carrefour is one of the three MVP chains, so at least part of the ingestion must run from an
Israeli address. Constraints: everything on free tiers; the repository is **public**; the dev
machine is a Windows 10 PC behind a TLS-intercepting filter (Netspark), but WSL 2 traffic is not
intercepted: all three portals return 200 from WSL with full TLS validation and their real
public CAs (data-sources.md §2.14).

## Decision

1. **One host in Israel runs the Worker for all chains**, including the chains that are reachable
   from abroad. We need an Israeli host for Carrefour anyway, and a future chain that blocks foreign
   addresses then works without new probes or a second deployment. One place to deploy, one place
   for secrets, one place to debug.
2. **The Worker gets a `--chains` option** (for example `--chains shufersal,carrefour`; also settable
   in configuration; the default is all configured chains). A chain can then be moved to another
   host by configuration only, with no code change. Implemented with the Worker wiring in stage 2.
3. **Development: the Worker runs in WSL 2 (Ubuntu), started by a systemd timer.** No self-hosted
   GitHub runner. The timer and how it gets its secrets are set up and documented in
   [dev-setup.md](../dev-setup.md) when the Worker can ingest (stage 2). Ubuntu's normal trust store is
   enough; the Netspark root is not added to WSL (ADR 0005).
4. **Production host: decided in stage 6.** The **preferred candidate is an Oracle Cloud Always Free
   VM in the Jerusalem region (`il-jerusalem-1`)**. Before committing to it, check:

   | Risk | What to check |
   |---|---|
   | **Carrefour may block Israeli cloud ranges**, not only foreign ones | **First, before anything else:** a 5-minute `curl` from the VM to all three portals (full TLS validation). If Carrefour times out, this candidate is out. |
   | **Idle reclamation** | Oracle may reclaim an Always Free VM whose CPU and network use stay under 20% (95th percentile) over 7 days. An hourly one-minute job fits exactly that pattern. Check whether upgrading to Pay As You Go (Always Free resources stay free) prevents it; Oracle's resource page does not say so. If upgrading, set budget alerts. |
   | **Capacity** | "Out of host capacity" errors are common for Ampere A1 shapes, including reports for Jerusalem. The AMD `VM.Standard.E2.1.Micro` (1/8 OCPU, **1 GB RAM**) is the realistic shape; the streaming parser and a capped .NET heap must fit in it. |
   | **Home region** | Always Free compute must be in the tenancy's **home region**, chosen at sign-up. Choosing Jerusalem ties all Always Free compute to it. Verify whether it can ever be changed. |
   | **Card requirement** | Sign-up requires a payment card for verification. Check the current terms (temporary holds, card types refused) before signing up. |

5. **What does not change:** GitHub Actions keeps CI (build, tests, migrations check) and the
   manual portal probe. A failed ingest for one chain still does not block the others. File-name
   times are converted from `Asia/Jerusalem` explicitly (ADR 0002), so the host's own time zone
   never matters.

## Alternatives considered

| Alternative | Why not chosen |
|---|---|
| **Everything in GitHub Actions** (the original plan) | Impossible: Carrefour drops connections from GitHub-hosted runners. |
| **Split by chain**: Shufersal and Rami Levy in GitHub Actions, only Carrefour in Israel | It keeps two chains on managed, free infrastructure, and an outage of the Israeli host would affect only Carrefour. Rejected for now: we need an Israeli host anyway, and the split means two deployments, two places for the database secret and the Cerberus credentials, two schedules to monitor, and a new probe whenever a chain is added. Decision 2 (`--chains`) keeps the split possible later by configuration only. |
| **A self-hosted GitHub runner on the dev PC** | GitHub recommends against self-hosted runners on public repositories: a pull request from a fork can change a workflow to run on the runner, which here means the developer's own machine, with its files, secrets and browser sessions. Approval gates reduce the risk but don't remove it. It is also unreliable: the PC must be on every hour. |
| **A local timer as the production host** | Same reliability problem: a weekend with the PC off triggers the 48-hour staleness warning for every store. Acceptable for development only. |
| **A proxy or VPN exit in Israel, with the Worker in GitHub Actions** | Still needs an Israeli host to run the proxy, plus a second moving part on every request. No simpler than running the Worker there. |

## Trade-offs

- **We give up GitHub Actions' managed, free scheduling** and take on running a host: OS updates,
  monitoring, and a way to deploy new Worker builds to it (stage 6).
- **During development, data is only as fresh as the PC is on.** Staleness warnings while the PC is
  off are expected and are not bugs.
- **One host is one point of failure** for all chains. A host outage stops all ingestion, and the
  48-hour warning makes it visible. `--chains` allows a quick partial move if needed.
- **The production choice rests on an untested assumption:** that Carrefour accepts Israeli cloud
  addresses. That's why it is the first check in stage 6, before any setup work.
- **Free-tier terms can change.** Oracle has changed its Always Free limits and idle rules before.
  If it changes them again, the stage 6 decision is revisited.
