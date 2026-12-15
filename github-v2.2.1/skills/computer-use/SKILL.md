---
name: computer-use
description: >-
  Safe, ultra-fast Windows desktop GUI automation (v2.0): glowing desktop active
  overlay (invisible to screenshots/OCR), hardware-level Triple-ESC emergency
  brake + clickable STOP pill, Human-Input Auto-Yield, per-task app scope fence,
  smart distraction/update auto-postpone guard, Flight Recorder + Muscle Memory
  reusable macros, built-in native Windows OCR (`desktop_ocr`,
  `desktop_click_text`), offscreen-pruned UI Automation, and event-driven
  `desktop_wait`. Use when the user asks to control native Windows applications,
  click/type in desktop software, inspect what is on screen, or automate
  multi-step desktop GUI workflows.
---

# Computer Use (Windows Desktop — v2.1)

Safe, transparent, high-speed Windows desktop automation with real-time human takeover protection and learned Muscle Memory shortcuts.

## Safety & Transparency Built Into v2.0

1. **Glowing Multi-Monitor Desktop Overlay (Remote-Desktop Friendly):**
   - While active, a click-through 8 px pulsing **cyan** border + top-center pill (`Computer Use Active · 3×ESC to STOP` + red **STOP** button) follows the active target monitor and stays above `WS_EX_TOPMOST` apps.
   - Turns **amber** when paused (human input yield, unexpected popup, or scope block) and flashes **red** when emergency-stopped.
   - Visible over Chrome Remote Desktop / AnyDesk / TeamViewer by default (auto-hides for ~25 ms during screenshots/OCR so captures stay 100% clean, while `CaptureLumaSample` insets past the border/pill with zero flicker; local-only monitors can optionally set `excludeFromCapture: true` for `WDA_EXCLUDEFROMCAPTURE`).
2. **Emergency Brake (Triple-Tap `ESC` or `STOP` Pill) & Continuous Human Auto-Yield:**
   - Triple-tapping `ESC` (within 750 ms, rollover-safe `Stopwatch` ticks) or clicking **STOP** immediately aborts any running step/batch/wait, releases held keys, and locks out input (`abortedByUser: true`).
   - Human-Yield stays armed across active input calls, `desktop_wait` polling, and a 4-second linger window between LLM turns so grabbing the mouse (>45 px), clicking, or typing even while the model thinks immediately yields control (`yieldedToHuman: true`).
   - **NEVER** call `desktop_safety(action="reset")` automatically after `abortedByUser` or `yieldedToHuman` — always report to the user and wait for explicit permission to resume.
3. **Per-Task App Scope (`set_scope`):**
   - On broad or multi-app tasks, ask the user whether to limit control to **specific app(s)** (default) or allow **whole Windows**.
   - Default for single-app requests: `desktop_safety(action="set_scope", scopeMode="app", allowedApps=[...])`. Apps launched via `desktop_launch_and_wait` auto-register. If `scopeBlocked: true` occurs, pause and ask the user whether to expand scope.
4. **Distraction & Popup Guard (`auto_postpone` default):**
   - Benign update reminders (e.g., Windows/software update toasts with *"Remind me later"* / *"Not now"*) are postponed/minimized automatically and logged.
   - Any other unexpected window/dialog (errors, warnings, security/UAC, clinical dialogs) pauses automation (`distractionDetected: true` + `ocrSummary`) — report it and ask the user's direct order before touching it.
5. **Muscle Memory & Redacted Flight Recorder (`desktop_memory`):**
   - Always pass `sensitive: true` on `desktop_type` for passwords/PINs so the Flight Recorder (`audit.jsonl`) masks them as `***`.
   - Before automating a familiar app flow, check `desktop_memory(action="list")` — if a matching shortcut exists, execute it in **1 call** via `desktop_memory(action="run", name=..., variables=...)`!
   - When `desktop_memory(action="suggest")` detects a pattern repeated **2–3+ times**, offer to save it as a parameterized Muscle Memory macro using `{{param}}` placeholders (never store literal passwords!).

## Fast Routing & Ultra-Fast Loop

- **Multi-step GUI workflows (2+ UI steps):** Define `desktop-operator` once per session via `define_subagent` (`EnableMCPTools: true`), embedding the 18-tool Cheat Sheet below in its `SystemPrompt` so it starts acting on Turn 1 with zero schema reads. Invoke with `Model: "flash"`.
- **Single quick lookup** (`desktop_info`, `desktop_windows(action="list")`, `desktop_ocr`, `desktop_safety(action="status")`, `desktop_memory(action="list")`): Call inline.
- **Execution order:**
  1. Check `desktop_memory(action="list")` for existing Muscle Memory macros.
  2. **Human Copy-First for Reports & Long Text:** Whenever extracting text from a report pane, text box, document, or editor (e.g., INFINITT `INF Text report`), NEVER scroll-and-OCR page by page! Call **`desktop_clipboard(action="copy_from", x=..., y=..., windowTitle=...)`** — it reads the entire verbatim text in ~10–120ms (via UIA TextPattern/ValuePattern or Click + `Ctrl+A` + `Ctrl+C`, restoring the user's clipboard afterward). Only fall back to `desktop_ocr` if `copy_from` returns empty.
  3. **Zero-Vision First:** `desktop_ui_tree(query=...)` for Win32/WPF/Qt controls; `desktop_ocr` / `desktop_click_text` (~160ms, zero image offload!) for IE mode, Electron, web apps, and MFC/PACS worklists.
  4. **Focus-Guarded Batch + Event Wait:** Use `desktop_batch` (with top-level `hwnd`/`windowTitle`) and `desktop_wait(waitForText / waitForElement / waitUntilStable)` instead of blind 5s sleeps.
  5. **Screenshots Only When Visual Needed:** `desktop_screenshot(grid=true, som=false)` (4-edge + interior `(x,y)` pills at native `maxWidth=1600`). Pass `returnImage: false` with `savePath` when only saving to disk.

## MCP Tool Cheat Sheet (Server: `computer-use_computer-use-desktop`, 18 Tools)

Embed this block in `desktop-operator`'s `SystemPrompt` to skip schema-reading turns:

- `desktop_info`: `{}` -> includes `ocrLanguages: [str]`
- `desktop_safety`: `{action: "status"|"reset"|"set_scope"|"set_distraction_policy"|"set_human_yield"|"overlay", scopeMode?: "app"|"desktop", allowedApps?: [str], distractionPolicy?: "auto_postpone"|"ask"|"ignore", enabled?: bool, overlayState?: "hidden"|"active"|"paused"|"stopped", overlayMessage?, autoHideMs?, excludeFromCapture?: bool}`
- `desktop_memory`: `{action: "list"|"save"|"run"|"delete"|"suggest"|"history", name?, description?, app?, params?: [str], steps?: [{tool, args, optional?, fallback?: {tool, args}}], variables?: {}, stepDelayMs?, minOccurrences?, limit?}`
- `desktop_windows`: `{action: "list"|"focus"|"minimize"|"maximize"|"restore"|"move_resize"|"close"|"launch", hwnd?, title?, processName?, x?, y?, width?, height?, program?, args?, workingDir?, includeUntitled?}`
- `desktop_ocr`: `{hwnd?, windowTitle?, monitorIndex?, x?, y?, width?, height?, query?, wordLevel?, maxResults?, scale?, lang?, compact?}`
- `desktop_click_text`: `{text, hwnd?, windowTitle?, x?, y?, width?, height?, occurrence?, offsetX?, offsetY?, button?, clicks?, ensureFocus?, scale?, lang?}`
- `desktop_ui_tree`: `{hwnd?, windowTitle?, query?, interactiveOnly?, maxDepth?, maxElements?, timeoutMs?, compact?}`
- `desktop_click_element`: `{elementId?, name?, automationId?, controlType?, hwnd?, windowTitle?, preferInvoke?, button?, clicks?}`
- `desktop_click`: `{x?, y?, button?, clicks?, modifiers?}`
- `desktop_type`: `{text, x?, y?, clearFirst?, pressEnter?, delayMs?, sensitive?}`
- `desktop_hotkey`: `{keys, repeat?, delayMs?}`
- `desktop_move_drag`: `{x?, y?, fromX?, fromY?, toX?, toY?, button?, steps?, durationMs?}`
- `desktop_scroll`: `{x?, y?, deltaY?, deltaX?}`
- `desktop_clipboard`: `{action: "get"|"set"|"clear"|"copy_from", text?, x?, y?, hwnd?, windowTitle?, selectAll?, preserveClipboard?, preferUia?}`
- `desktop_wait`: `{ms?, windowTitle?, processName?, hwnd?, waitForText?, waitForElement?, waitForChange?, waitUntilStable?, stableMs?, pollMs?, timeoutMs?}`
- `desktop_screenshot`: `{hwnd?, windowTitle?, monitorIndex?, x?, y?, width?, height?, grid?, gridStep?, som?, somMaxElements?, ocr?, showCursor?, maxWidth?, format?, quality?, compact?, returnImage?, savePath?}`
- `desktop_launch_and_wait`: `{program, args?, workingDir?, windowTitle?, reuseIfOpen?, timeoutMs?, settleMs?, focus?, inspectQuery?, ocrQuery?, screenshot?}`
- `desktop_batch`: `{steps: [{tool, args}], hwnd?, windowTitle?, processName?, ensureFocus?, stopOnError?, stepDelayMs?}`

## Tooling Modes & Windows Constraints

- **Primary (MCP):** `computer-use_computer-use-desktop` (18 tools above).
- **Fallback (CLI):** `%USERPROFILE%\.gemini\config\plugins\computer-use\bin\computer-use.exe <cmd> [opts]`. See [CLI Reference](./references/cli-reference.md).
- **Elevated (Admin) windows & UAC:** Windows UIPI blocks synthetic input from standard-privilege processes into elevated windows. Stop and inform the user instead of retrying.
