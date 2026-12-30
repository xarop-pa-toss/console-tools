# Project Roadmap

> Living intent document. The defense against scope creep and the guide for
> controlled evolution. If work stops serving the intent below, stop and re-read.

## Status

- **v0 — intent locked, architecture decisions open.** (2026-12-28)
- **Progress (2026-12-28):** Phase 0 ✅, Phase 1 ✅, Phase 1.5 ✅. Build 0 warnings /
  0 errors; 225 tests green (160 Core, 65 Tui). Next: **Phase 2 (agent runtime)** —
  open decisions D2 (agent form), D3 (transport/auth), D5 (winget execution identity).
- **Progress (2026-12-30):** Phase 1.5 follow-ups ✅ (filters, fuzzy search,
  Ctrl+C cancel/back, search-based install; 426 tests green). Design for
  packages & tools: **`docs/PACKAGES-AND-TOOLS.md`** — Phase 1.6 added; open
  design decisions P-1..P-4 there.
- Owner: operator (Ricardo). Maintained by the CEO role.
- Nothing in this file is code. Code is dispatched only after the intent and the
  relevant decision are confirmed.

---

## Intent (the thing we are actually building)

A **fleet software-state controller + agent pair for Windows machines you
administer**, reachable over networks you control (L2TP / WireGuard VPNs), that
runs *behind* a TUI (or any other interface).

Three sentences that define it:

1. **Controller** (on the admin machine): holds *desired software state* — default
   program packages, per-client or per-group assignments, update intent — knows
   which clients are reachable, and dispatches work to them.
2. **Agent** (on each client machine): a long-running Windows-side runtime that
   reports *actual software state* and executes work using pluggable tools —
   **WinGet first** (software tool), **TeleDroid** (scrcpy wrapper for unattended
   Android control) as a non-software tool — all behind one contract.
3. **Interface** (the TUI you were hand-coding, or anything else): a *presentation*
   layer over the controller/agent core. It owns no domain logic.

The product is a small configuration-management loop:

```
desired state (controller)  ──diff──▶  jobs  ──transport──▶  agent (tool: win get, …)
actual state (agent)        ◀──────── report ──────────────  agent
                              reconcile
```

Everything else is implementation detail.

## What the product is NOT

- Not a "winget TUI". The TUI is one interface; the core is headless.
- Not a package repository / app store.
- Not cross-platform.
- Not a VPN manager (VPN is an input assumption; optional tunnel activation is a
  late convenience, not the point).
- Not a cloud/SaaS. No central server outside the operator's machines.

---

## Current state vs. intent (the gap)

The repo is **one third of the local winget wrapper**, zero of the distributed
core, with UI coupled into the domain.

| Piece | Intent | Actual |
|---|---|---|
| Headless winget core | shared by TUI + agent | coupled to `AnsiConsole` / `Console.*`; not reusable by an agent |
| Local wrapper ops (install/uninstall/upgrade/export/import) | works | list only; rest is stubbed/commented |
| Controller | core of the product | does not exist |
| Agent runtime | core of the product | does not exist |
| Transport / auth | Windows auth, over VPN | does not exist |
| Desired-state packages | install/update remotely | does not exist |
| Reachability indicator | try to reach agent, show status | does not exist |
| Interface | thin presentation | tall presentation, contains domain logic |
| Build | solution builds | `console-tools.slnx` references a missing project → solution build fails |
| Tests | protect core | none |

**The single most valuable seed already present:** `ProgramInfo`, `Resultado`,
`ExportJsonDTO`. That vocabulary is the start of the agent↔controller contract.
Almost everything else in the current code is local-app scaffolding the agent will
not reuse.

---

## Locked decisions

- **D0 — The product is controller + agent. The TUI is an interface.** Domain logic
  must be headless and reusable by both sides. *(operator, 2026-12-28)*
- **D0a — UI never owns domain logic.** `AnsiConsole`, `Console.*`, panels,
  prompts, spinners live only in presentation projects. Domain libraries take
  `IProgress<T>`/events and return data. *(consequence of D0)*
- **D0b — One console owner.** Logs go to file only; Spectre/one renderer owns the
  terminal; child processes never write to a live prompt. *(root-cause fix for the
  rendering problems)*
- **D0c — One winget source of truth: raw winget.** *(operator ratified,
  2026-12-28)* Raw `winget` shell-out only; WGet.NET is retired once the raw
  adapter passes its tests (Phase 1). Rationale: the controller must handle
  heterogeneous Windows/winget versions across agents, the agent needs
  process/job control (cancellation, exit-code mapping, streamed output), and the
  Core contract must not depend on a third-party winget client library.

- **D1 — Product name: Motor d'Arranque.** *(operator, 2026-12-28)*
  Code identity is `MotorDArranque` (no space/apostrophe — C# identifiers can't
  carry either). All namespaces become `MotorDArranque.*`; the Core assembly is
  `MotorDArranque.Core`; the current TUI app becomes `MotorDArranque.Tui`; the
  solution is renamed accordingly. `ConsoleTools.*` namespaces retire.

- **D6 — Tools are first-class; not all tools are software tools.** *(operator,
  2026-12-28)* TeleDroid (scrcpy wrapper for unattended Android remote control)
  is a tool in the same ecosystem alongside the winget software tool. The contract
  separates a general tool/operation surface from the software-state capability:
  desired-state manifests apply only to software tools; action tools expose their
  own operations. TeleDroid is not part of the Core DLL; it becomes a tool adapter
  in Phase 6.
  **Tools are optional modules, installed/enabled as the operator sees fit.** The
  agent core does not hard-depend on winget or TeleDroid; a client may carry any
  subset. The agent advertises its available tools/capabilities and the controller
  adapts its interface to what each client actually has.

- **D7 — Agent local companion GUI.** *(operator, 2026-12-28)* The agent ships a
  small local desktop application so the operator can interact with winget
  graphically when connected to a customer's machine where the agent is installed.
  It is another front-end over Core / the agent's local link — it must not
  reimplement winget or duplicate domain logic. It sits alongside the service (D2):
  the headless service owns jobs/state; the companion renders them and submits
  operations. **Framework ratified: WinForms** on `net10.0-windows` *(operator,
  2026-12-28)*; tray via `NotifyIcon`, single-exe friendly. **Styling target:
  Veeam Agent for Windows-style layout** — clean chrome, left/side navigation,
  card/panel sections, status areas — using the **project colours**
  (`Styles.Base`: Turquoise2 on Violet, etc.), not Veeam's palette. Still to
  decide when the service exists: how the companion reaches it (e.g. local named
  pipe with Windows auth).

## Open decisions (operator must choose before the dependent phase)

- **D2 — Agent form.** Proposed: **Windows service (headless, job queue, local
  state) + thin tray companion** for presence/status. Alternative: no service,
  drive the client via WinRM/scheduled task. *Recommendation: service + tray —
  it is the only form that survives controller-offline, long installs, and gives
  the presence indicator you wanted.*
- **D3 — Transport + auth.** Proposed: **agent listens on the VPN interface,
  controller authenticates with Windows Negotiate (Kerberos on domain, NTLM with
  explicit creds for workgroup/local admin); agent authorizes an allowlist of
  principals.** Alternatives: WinRM (no custom listener, weaker structured
  protocol, harder "tools") or SMB/WMI/DCOM (no service, Windows auth free, no
  structured presence). *Needs a spike before Phase 3 locks it.*
- **D4 — Controller interface.** Proposed: controller core is headless too; the TUI
  is one controller "skin". Alternative: controller is TUI-first.
  *Consequence (operator intent, 2026-12-28): the controller core must be usable
  by any front-end — a webapp, CLI, or GUI — not just the TUI. A second front-end
  should be additive, not a rewrite. Whether the controller is ALSO exposed as a
  network/HTTP service (for a webapp running on another machine) is a separate,
  later decision — not Phase 0.*
- **D5 — Winget execution identity.** If the agent service runs as `LocalSystem`,
  winget installs are machine-scope and per-user installers can fail; decide
  whether that is acceptable (usually *yes* for fleet installs) or whether jobs
  should run as a specific account / the interactive user.

---

## Ramifications to keep in view (things that bite later)

1. **Windows auth is not one thing.** Kerberos only works for domain accounts with
   correct DNS/SPN; local admin accounts use NTLM. NTLM with explicit creds works
   over a VPN but is pass-the-hash exposed if a machine is compromised. Keep all
   traffic on the VPN; treat TLS/cert auth as a later hardening step.
2. **A listener on every client is attack surface.** Bind to the VPN interface,
   require auth, allowlist principals. Never trust "reachable" as "authorized".
3. **Running tools as SYSTEM changes behaviour.** WinGet under SYSTEM ≠ WinGet as
   a user. Validate what "install/upgrade" means before promising remote updates.
4. **Remote jobs must be a state machine.** VPNs drop mid-install. Jobs need
   queued/running/done/failed + idempotency + result capture, or the controller
   loses track.
5. **Version types are inconsistent across the two winget paths.** WGet.NET returns
   `System.Version` (comparison is fine there); the `ProgramInfo`/export path carries
   versions as strings. Reconcile logic needs one normalized version model, and note
   winget can emit versions `System.Version` cannot parse (`Unknown`, prerelease tags).
6. **The contract is the highest-value artifact.** Build the shared contract
   project before any transport or agent UI. Controller, agent, and TUI must
   compile against the same types.
7. **Encoding.** Mixed BOM/no-BOM files with accented text produce mojibake in the
   terminal. Standardize UTF-8 and fix before the TUI work is called "done".

---

## Phases (each has an exit criterion; do not start the next before it)

### Phase 0 — Core contract + repo health
- Confirm D1–D5.
- Create the headless **Core** library: models (`SoftwareItem`, `SoftwareState`,
  `Job`, `JobResult`, `PackageManifest`/desired state), tool identity/capability
  descriptor, general tool surface plus the software capability (`ISoftwareTool`),
  transport interface (`IAgentLink`), provider interfaces.
- Fix the solution (remove dangling test reference), standardize encodings, add a
  test project.
- **Exit:** contract types compile; solution builds; interfaces documented; no
  UI types referenced from Core.

### Phase 1 — Decouple and finish the local winget wrapper
- Move all Spectre/Console usage out of winget routines; report via
  `IProgress<T>`/events.
- Implement install / uninstall / upgrade / export / import in Core.
- TUI becomes thin presentation over Core; single console owner; fix column
  rendering with Spectre primitives; file-only logs.
- **Exit:** list + install + upgrade + uninstall work locally through Core with
  zero rendering corruption; Core has no presentation dependency; Core unit-tested.

### Phase 1.5 — Local wrapper UX follow-ups *(operator feedback, 2026-12-28)*
- Inventory entry grouped/unfolded into: **Load full list (with updates)** and
  **Load last list** (only shown when a cached full snapshot exists); divider lines
  between menu groups.
- **Inventory filters (operator refined 2026-12-29):** radio choice between
  **Installed by winget/store** (provenance — Microsoft Store source or WinGet
  install markers; best-effort) and **Managed by winget/store** (source is
  winget/msstore), plus a **"Has available updates"** toggle. Known constraint:
  `winget export` only returns winget/msstore-sourced packages and winget does not
  record install provenance reliably (only some portable/EXE installs leave ARP
  markers such as `WinGetPackageIdentifier` or `InstallSource` under `\WinGet\`).
- Operation prompts (Actualizar / Desinstalar) expose a visible way back to the
  list and to the main menu (hint and/or selectable "Voltar").
- "Pacotes de Programas" builder: create a package by pick-and-choosing installed
  programs *and* by searching the winget catalog (Core gains raw `winget search`
  capability + parsing, tested).
- **Exit:** all three work in the TUI; build/tests green; Core additions tested;
  Core still UI-free.

### Phase 1.6 — Pacotes store + Ferramentas catalog *(design: `docs/PACKAGES-AND-TOOLS.md`)*
- **Pacotes de Programas:** durable manifest store (`%LOCALAPPDATA%\MotorDArranque\packages\`),
  list/view/install-locally/delete in the Pacotes section; schema v1 (+ optional
  `description`); existing create/import/export preserved.
- **Ferramentas (new main-menu section):** local tool-definition catalog
  (`%LOCALAPPDATA%\MotorDArranque\tools\*.tool.json`), seeded with the TeleDroid
  descriptor; list/detail/import/delete; "Enviar instalação ao agente…" wired in Phase 3.
- **Core:** `ToolPackage` + `ToolArtifact` models (JSON round-trip/validation tests),
  `ToolManagement` constants (`agent.tools` / `tools.install` / `tools.remove`,
  manifest argument), package manifest description + validation helpers.
- **Contract for sending (used in Phase 3):** Pacote → one `software.install` job per
  package against the agent's advertised software tool (capability `software`);
  Ferramenta → `agent.tools` / `tools.install` job carrying the tool-manifest JSON.
- **Exit:** packages persist across temp cleanup and can be listed/installed locally;
  Ferramentas lists the TeleDroid definition; Core tool-manifest models tested;
  build/tests green.

### Phase 2 — Agent runtime
- Service host (or chosen D2 form), local job queue, inventory snapshot, result
  persistence, job state machine.
- Tool host/registry: which tools are installed/enabled on this client, capability
  advertisement (no hard dependency on any specific tool).
- Heartbeat / presence signal.
- **Exit:** agent installs + starts as a service, executes a queued job, reports
  inventory; survives restart.

### Phase 2b — Agent local companion GUI
- Small Windows desktop app (WinForms recommended — D7) as another front-end over
  the agent/Core contract: inventory table, install/upgrade/uninstall, per-item
  results, agent/tool status; optional tray icon via `NotifyIcon`.
- Talks to the local agent service over an authenticated local link (decided with
  D7/D3); never spawns winget directly or duplicates domain logic.
- **Exit:** on a client machine, the companion lists software and runs
  install/upgrade/uninstall through the running agent service, with the same
  results the controller would see.

### Phase 3 — Controller ↔ agent transport + Windows auth
- Implement chosen D3 transport; authorize allowlist; controller "clients" view
  with reachability indicators; dispatch job, collect result.
- Controller send flows: **Pacote → agente** (one `software.install` job per
  package on the agent's advertised software tool) and **Ferramenta → agente**
  (`agent.tools` / `tools.install` job with the tool-manifest JSON; agent verifies
  sha256, extracts, registers, advertises the capability).
- **Exit:** from controller: see client inventory, submit a job, receive result;
  send a Pacote and a Ferramenta to an agent; a non-allowlisted principal is rejected.

### Phase 4 — Desired-state packages (the actual payoff)
- Package manifest; assignments to client/group; diff actual vs desired;
  reconcile (install missing, upgrade outdated).
- **Exit:** assign a default package to a client and it converges; "update all
  outdated software" works remotely with per-item results.

### Phase 5 — VPN assist (the "amazing" convenience)
- Reachability probe (already feeds Phase 3 indicators).
- Optional controller-driven tunnel activation: Windows VPN via `rasdial`/RasDial,
  WireGuard tunnel service start/stop; show tunnel state.
- **Exit:** controller reports tunnel up/down and can optionally bring one up
  before probing reachability.

### Phase 6 — More tools behind the same contract
- Second tool adapter: **TeleDroid** (scrcpy wrapper, unattended Android device
  control) through the general tool surface — a non-software tool, proving the
  contract is not just package installs.
- **Exit:** winget (software-state) and TeleDroid (device-action) drive from the
  same controller/agent path; adding a third tool requires no controller change.

---

## Scope-creep defenses (explicit anti-goals, in force now)

- Do **not** touch transport/auth before Phase 1 exit (Core is headless).
- Do **not** build a second tool adapter before the first tool works
  controller→agent end-to-end.
- Do **not** build the tray UI before the service runs headless.
- Do **not** build VPN automation before the reachability probe exists.
- Do **not** add package repositories, version pinning policies, or rollback
  frameworks before the Phase 4 reconcile loop works once.
- Do **not** pursue cross-platform or non-Windows remote management until one
  Windows client is managed end-to-end.
- **Never** let a domain library reference `Spectre.Console` or `System.Console`.
- **Never** add a second renderer that writes to the terminal while a prompt is
  live.

## Failure patterns to watch (the ones this repo already showed)

- **Correctness / polish trap:** refining menu styling, DI, logging, and logos
  while every mutating operation stayed stubbed. Reward *converging the loop*.
- **Inference drift:** building "a winget TUI" when the intent was a fleet-state
  controller. Re-read the Intent section often.
- **Duplication:** two winget code paths (WGet.NET + raw) = two truths.
- **Name drift:** four names for one thing makes the controller/agent split
  ambiguous. Resolve D1 early.

## Definition of done (the vision realized)

From one controller interface, on a machine you reach over your VPN, you can:
see every managed client and whether it is reachable; see installed software and
outdated packages per client; define default program packages; assign them;
reconcile (install/upgrade) remotely with per-item results; and add another
management tool later without redesigning the controller.
