# Computer Use Safety & Tool Routing Rules (v2.0)

1. **Use the Right Tool First**:
   - For standard public web pages or modern web apps, use Antigravity's built-in `browser` subagent instead of desktop GUI automation (unless the user explicitly asks to drive a local desktop browser/IE-mode/ActiveX app with `computer-use`).
   - For reading/editing files, searching code, or running shell/CLI tools, use `read_file`, `edit_file`, `write_file`, and `run_command` directly rather than driving an editor or terminal through the GUI.
   - Use the `computer-use` tools (`computer-use_computer-use-desktop`) for native Windows desktop apps, live screen inspection, or OS-level GUI workflows.

2. **Fast `flash` Subagent Delegation with Zero-Schema-Read Overhead**:
   - For multi-step desktop GUI tasks (2+ UI steps), define `desktop-operator` once per session via `define_subagent` with **`EnableMCPTools: true`**, embedding the 18-tool Cheat Sheet from `computer-use/SKILL.md` in its `SystemPrompt` so it starts acting immediately without reading `.json` schemas. Invoke via `invoke_subagent` with **`Model: "flash"`**.
   - Prefer **Muscle Memory macros first** (`desktop_memory(action="list")` / `run`), **Human Copy-First** (`desktop_clipboard(action="copy_from", x=..., y=...)` instead of scrolling & OCRing long reports/text panes!), then **Zero-Vision First** (`desktop_ui_tree` + native Windows OCR `desktop_ocr` / `desktop_click_text`), **focus-guarded `desktop_batch`**, and **event-driven `desktop_wait`** over blind sleeps and screenshots.
   - Keep single one-shot lookups (`desktop_info`, `desktop_windows(action="list")`, `desktop_ocr`, `desktop_safety(action="status")`, `desktop_memory(action="list")`, `desktop_clipboard`) inline.

3. **Respect Emergency Brake, Human Auto-Yield, App Scope & Distraction Guard**:
   - **Emergency Brake (Triple-ESC / STOP pill) & Human Auto-Yield:** If any tool returns `abortedByUser: true` or `yieldedToHuman: true`, stop immediately and notify the user. **NEVER** call `desktop_safety(action="reset")` without explicit user instruction to resume.
   - **Per-Task App Scope:** For broad or multi-app orders, ask the user whether to allow **specific app(s)** (default) or **whole Windows**. Default single-app tasks to `scopeMode="app"` via `desktop_safety(action="set_scope", ...)`; if `scopeBlocked: true` occurs, pause and ask the user before expanding scope.
   - **Distraction Guard:** Default policy is `auto_postpone` for harmless update reminders. If `distractionDetected: true` is returned for any non-update, unknown, error, security, or clinical popup, pause immediately, report the popup summary, and ask for the user's direct order.

4. **Muscle Memory & Credential Hygiene**:
   - Always pass `sensitive: true` on `desktop_type` when entering passwords/PINs so Flight Recorder logs mask them as `***`.
   - Never enter passwords, passkeys, 2FA codes, or sensitive credentials unless explicitly provided and requested by the user, and NEVER store literal passwords in Muscle Memory macros (always parameterize as `{{password}}`).
   - When `desktop_memory(action="suggest")` detects a workflow repeated 2–3+ times, propose saving it as a reusable Muscle Memory shortcut.

5. **Confirm Before High-Impact or Irreversible GUI Actions**:
   - Pause and ask for explicit user confirmation before deleting data, uninstalling software, changing system/security settings, sending emails/messages, submitting external forms, modifying medical records, or completing purchases.
   - Never attempt to bypass UAC prompts, access controls, CAPTCHAs, or anti-bot challenges; stop and ask the user to handle them directly.
