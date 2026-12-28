# AGENTS.md

**Project roadmap:** PROJECT-ROADMAP.md — the living plan that gates scope creep and guides controlled evolution. Read it before doing any work in this repo.

## Intent anchor (short form)

This repo is a **fleet software-state controller + agent pair for Windows**,
reached over the operator's VPNs. The TUI is only an interface over the core.

- **Controller** holds desired software state and dispatches work.
- **Agent** runs on clients, reports actual state, executes work via pluggable
  tools (WinGet first).
- **Interface** (TUI or anything else) is presentation only.

## Non-negotiable invariants

- Domain/core code is **headless**: no `Spectre.Console`, no `AnsiConsole`, no
  `System.Console` in domain libraries.
- **One console owner**: logs to file only; a single renderer owns the terminal;
  child processes must not write into a live prompt.
- **One source of truth per tool** (one winget adapter).
- Shared contract types are the single source of truth across TUI, agent, and
  controller.

## Open decisions

See PROJECT-ROADMAP.md → "Open decisions" (D1–D5). Do not start the dependent
phase until the decision is confirmed by the operator.
