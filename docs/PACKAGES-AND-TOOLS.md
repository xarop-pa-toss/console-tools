# Pacotes de Programas & Ferramentas — design

Status: **proposed** (2026-12-30) — awaiting operator ratification of the open
decisions at the end. Design lives here; implementation is Phase 1.6 (local)
and the send paths land with Phase 3.

This document defines two separate, portable JSON artifacts:

- **Pacote (package manifest)** — a list of software packages to install via a
  *software tool* (WinGet today). Answers "what programs do I want on these
  machines?".
- **Ferramenta (tool package)** — an installable Motor d'Arranque *tool module*
  (TeleDroid first). Answers "which extra capability do I want the agent to
  gain?".

They are deliberately **not the same thing** (D6): packages feed the software
capability (`ISoftwareTool`); tools are optional modules an agent installs and
then advertises as a capability (`ToolDescriptor`).

---

## 1. Pacote — package manifest

### 1.1 Model (already in Core, `MotorDArranque.Core.Software.PackageManifest`)

```json
{
  "schemaVersion": 1,
  "name": "Escritório Base",
  "description": "Programas base para postos de trabalho",
  "packages": [
    { "id": "Git.Git" },
    { "id": "7zip.7zip", "version": "25.01", "source": "winget" }
  ]
}
```

| Field | Meaning |
|---|---|
| `schemaVersion` | Starts at `1`. Readers reject > supported; readers ignore unknown fields. |
| `name` | Human name (display). |
| `description` | Optional, new (additive, default `""`). |
| `packages[].id` | Required, non-empty, unique case-insensitively (trimmed). |
| `packages[].version` | Omitted/`null` = **latest** (resolve at install time). Set = exact pin. |
| `packages[].source` | Optional tool source (e.g. `winget`, `msstore`); omitted = tool default. |

Rules:
- Validation: non-empty `schemaVersion` supported, non-empty ids, dedupe by id,
  trim fields. Empty package list is valid (no-op).
- The existing `winget export` JSON (`Sources` root) stays importable via
  `WingetExportParser` (already supported by `ManifestFile.Parse`).
- Version policy: the builder should stop pinning `FromInstalled` versions by
  default — a package is normally "latest"; an operator can pin explicitly
  (open decision P-1).

### 1.2 Storage & lifecycle

- **Store:** `%LOCALAPPDATA%\MotorDArranque\packages\<slug>.json` (persistent,
  survives temp cleanup). Slug from `name` (safe chars, lower-case); name
  collision gets `-2`, `-3`…; manifest `name` remains the display name.
- **Old temp location** (`%TEMP%\MotorDArranque\manifests`) is legacy: keep
  import working, optionally offer to copy existing files.
- **Pacotes de Programas** section actions (Phase 1.6):
  - **Listar pacotes guardados** (name, count, modified) — view a package's
    contents as a table.
  - **Criar pacote** (exists: installed picks + catalog search).
  - **Importar manifesto** (app JSON or winget export — exists).
  - **Exportar dos instalados** (winget export → manifest — exists).
  - **Instalar pacote localmente** — per-package `ISoftwareTool.InstallAsync`
    with per-item outcomes (cancellable); this is the local proof of "install
    the list". (Reconcile against installed version is Phase 4.)
  - **Apagar pacote**.
  - **Enviar para agente…** — enabled once Phase 3 agents exist (below).

### 1.3 Sending a Pacote to an agent (contract — Phase 3)

No new transport type is needed. A manifest is expanded by the controller into
one job per package, so each item has its own state/result/retry/cancel:

```
for each requirement in manifest.packages:
    OperationRequest {
      ToolId    = <agent's tool whose ToolDescriptor.Capabilities contains "software">,
      Operation = "software.install",                       // SoftwareOperations.Install
      Arguments = { "id": <id>, "version": <version?>, "source": <source?> }
    }
```

- ToolId is **not hardcoded** to `winget`: it is picked from
  `AgentInfo.Tools` (capability `software`). If an agent has no software tool,
  the controller refuses with a clear message ("agente sem ferramenta de
  software").
- The manifest file itself is never executed by the agent; it is a controller
  artifact. A copy may travel in the job for display/audit, not required.
- UI flow (Phase 3): Pacotes → *Enviar para agente…* → pick agent(s) (reachable,
  with `software`) → preview (what will be installed per target) → dispatch →
  per-item job status view.
- Idempotency: retrying a package re-sends only packages whose job did not
  succeed; install is tolerant of already-installed (Core `InstallAsync` maps
  exit codes).

---

## 2. Ferramenta — tool package module

### 2.1 Model (new, Core: `ToolPackage` + `ToolArtifact`)

```json
{
  "schemaVersion": 1,
  "id": "teledroid",
  "name": "TeleDroid",
  "version": "0.1.0",
  "description": "Controlo remoto não assistido de dispositivos Android (wrapper scrcpy).",
  "capabilities": ["device.control"],
  "requirements": ["adb"],
  "entryPoint": "TeleDroid.exe",
  "artifacts": [
    {
      "name": "teledroid-win-x64.zip",
      "url": "https://github.com/xarop-pa-toss/console-tools/releases/download/teledroid-v0.1.0/teledroid-win-x64.zip",
      "sha256": "<hex-sha256-of-zip>",
      "platform": "windows",
      "arch": "x64"
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `id` | Stable tool id (lower-case) = future `ToolDescriptor.Id`. |
| `version` | Tool module version. |
| `capabilities` | Advertised capability ids (`device.control`, … see `ToolCapabilities`). |
| `requirements` | External prerequisites the agent must report/check (e.g. `adb`). Informational + preflight. |
| `entryPoint` | Executable/script inside the extracted artifact to launch. |
| `artifacts[]` | One per platform/arch; `sha256` mandatory; URL = where the agent downloads it (GitHub Releases recommended, decision P-3). |
| `schemaVersion` | Same discipline as packages. |

Installed tool descriptor advertised by the agent stays the existing
`ToolDescriptor` (`Id, DisplayName, Version, Description, Capabilities`),
built from the tool package. `ToolPackage` = installable artifact;
`ToolDescriptor` = what the agent advertises once installed.

### 2.2 Tool catalog & "Ferramentas" section (Phase 1.6)

- **Catalog store:** `%LOCALAPPDATA%\MotorDArranque\tools\<id>.tool.json`
  (one file per tool definition). Seeded with `teledroid.tool.json`.
- **Main menu** gains a separate **Ferramentas** section (beside Pacotes de
  Programas):
  - **Listar ferramentas** — name, id, version, capabilities, requirements.
  - **Ver detalhes** — artifacts, URL, sha256, entry point.
  - **Importar ferramenta** (`.tool.json` file) — same pattern as manifest import.
  - **Apagar** definition.
  - **Enviar instalação ao agente…** — enabled in Phase 3; before that shows
    a clear "requer agente (fase 3)" notice rather than being silently absent.
- It is separate from Pacotes on purpose: TeleDroid is not a WinGet package and
  never enters a `PackageManifest`.

### 2.3 Sending a Ferramenta installation to an agent (contract — Phase 3)

Tool installation is agent-level (a tool cannot install another tool), so
Core gets a reserved manager identity + operation constants, e.g.
`ToolManagement { ManagerToolId = "agent.tools"; Install = "tools.install";
Remove = "tools.remove"; ManifestArgument = "manifest"; }`:

```
OperationRequest {
  ToolId    = "agent.tools",
  Operation = "tools.install",
  Arguments = { "manifest": "<the ToolPackage JSON, compact>" }
}
```

Agent-side behaviour (Phase 2 tool host + Phase 3):
1. Validate manifest (`schemaVersion`, id, artifact for current platform/arch).
2. Download artifact to temp; **verify sha256** (reject mismatch).
3. Extract into `%PROGRAMDATA%\MotorDArranque\Tools\<id>\<version>\`.
4. Check `requirements` (report missing, e.g. adb) — warn/fail predictably.
5. Register the tool: subsequent `AgentInfo.Tools` includes the built
   `ToolDescriptor` (capability `device.control` for TeleDroid) and the agent
   can dispatch its operations (`ITool.ExecuteAsync`).
6. `tools.remove` unregisters; running instances must be stopped first.

Security: sha256 mandatory; artifact URLs must be https; agent never executes
anything from the manifest except the declared `entryPoint` after extraction
into its own tools directory. Controller-pushed artifacts (agent fetches from
the controller over the VPN instead of GitHub) are an optional later mode
(decision P-3).

### 2.4 TeleDroid first tool

- Tool id `teledroid`, capability `device.control`, entry point `TeleDroid.exe`.
- Artifact = zip built from our `src/TeleDroid` wrapper + bundled scrcpy
  win64 binaries (the wrapper is our own code; scrcpy is third-party).
- `requirements: ["adb"]` — TeleDroid needs Android platform-tools on the
  machine (declared, checked; installing it can be a separate package).
- The Phase 6 TeleDroid adapter implements `ITool` (device actions) inside the
  agent once the tool module is installed; controller shows Ferramentas/TeleDroid
  actions only on agents that advertise `device.control`.

---

## 3. Storage summary

| What | Where (local TUI/controller) | Agent (later) |
|---|---|---|
| Packages (manifests) | `%LOCALAPPDATA%\MotorDArranque\packages\*.json` | — (not stored on agent; arrives as jobs) |
| Tool catalog definitions | `%LOCALAPPDATA%\MotorDArranque\tools\*.tool.json` | — |
| Installed tool modules | — | `%PROGRAMDATA%\MotorDArranque\Tools\<id>\<version>\` |
| Agent state/jobs/logs | — | `%PROGRAMDATA%\MotorDArranque\{state,jobs,logs}` |

Paths are app-owned constants (TUI `AppPaths`, agent its own) — never hardcoded
in Core models.

---

## 4. Implementation chunks

1. **Core additions (Phase 1.6):** `PackageManifest.Description` (additive);
   `ToolPackage`, `ToolArtifact` models + JSON round-trip/validation tests;
   `ToolManagement` constants; validation helpers (package/tool manifest).
2. **TUI package store (Phase 1.6):** durable `packages` directory in
   `AppPaths`; Packages section lists saved packages, view, install locally
   (per-item outcomes, cancellable), delete; builder writes into the durable
   store; keep import/export.
3. **TUI Ferramentas section (Phase 1.6):** tool catalog store + seed
   `teledroid.tool.json`; list/detail/import/delete; "Enviar para agente…"
   placeholder tied to Phase 3.
4. **Agent tool host + manager (Phase 2/3):** install/remove operations,
   sha256 verification, extraction, registration, `AgentInfo` advertisement.
5. **Controller send flows (Phase 3):** package → per-package `software.install`
   jobs; tool → `agent.tools / tools.install` job; per-item status.
6. **Phase 4/6:** desired-state reconcile uses packages; TeleDroid `ITool`
   adapter consumes the installed module.

---

## 5. Open decisions (operator)

- **P-1 — Package version pinning.** Recommend: manifest entries default to
  **latest** (unpinned); only an explicit operator choice pins a version.
  (Current builder pins installed versions when picking from installed; would
  change to unpinned default.)
- **P-2 — Persistent storage root.** Recommend `%LOCALAPPDATA%\MotorDArranque`
  for packages and tool catalog (per-user, no admin needed). Alternative:
  `%PROGRAMDATA%` (shared by all users) — only needed if the agent reads the
  same catalog, which it should not (it receives tool packages via jobs).
- **P-3 — Tool artifact source.** Recommend GitHub Releases URL + mandatory
  sha256; a later option can let the controller serve the artifact over the VPN
  for isolated customer networks. Confirm.
- **P-4 — Ferramentas local install.** Should the Ferramentas section also
  offer "instalar nesta máquina" (useful to test TeleDroid locally before
  agents exist), or only "enviar para o agente"? Recommend offering both.
