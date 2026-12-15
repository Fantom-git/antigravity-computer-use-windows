# Computer Use for Windows (`v2.2.1`)

A **zero-dependency, single-binary Windows desktop MCP server & CLI** (`~160 KB` native x64 `.exe`, compiled using Windows' built-in `.NET Framework 4.8` `csc.exe` — no Python, Node.js, Docker, or Tesseract required).

Built for **Antigravity** (plug-and-play plugin) and compatible with **any MCP client** (**Claude Desktop**, **Claude Code**, **OpenAI Codex CLI**, **Cursor**, **Windsurf**, **VS Code Copilot**).

---

## Highlights (`v2.2.1`)

- **Zero-Vision-First Speed:**
  - **Built-in Native Windows OCR (`desktop_ocr`, `desktop_click_text`):** Offline in-memory `Windows.Media.Ocr` (~150–220 ms) returning exact physical `(cx, cy)` pixel coordinates with zero image offload — supports **2× bicubic upscaling** (`scale: 2.0`) for small 8–10 pt legacy Win32/MFC fonts and multi-language `lang` selection.
  - **Human Copy-First (`desktop_clipboard` `copy_from`):** Extracts full verbatim text from reports/editors in ~10–130 ms (via UIA `TextPattern`/`ValuePattern` or `Click → Ctrl+A → Ctrl+C`) while preserving your previous clipboard (text, images, and file lists).
  - **Offscreen-Pruned UI Automation (`desktop_ui_tree`, `desktop_click_element`):** Fast `CacheRequest`-backed traversal with semantic `Invoke`/`Toggle`/`Select`.
  - **Smart Event-Driven Waiting (`desktop_wait`):** `windowTitle`/`processName`, `waitForText` (OCR), `waitForElement` (UIA), and `waitForChange`/`waitUntilStable` (inset luma diff — zero blind 5 s sleeps).
  - **4-Edge + Interior Coordinate Grid (`desktop_screenshot`):** Native 1:1 sharpness up to `maxWidth: 1600` with 4-edge axis labels and interior `(x, y)` intersection pills every 200 px.
- **Human-in-the-Loop (HITL) Safety Layer (`desktop_safety`):**
  - **Glowing Multi-Monitor Active Overlay:** Click-through 8 px pulsing **cyan** border + top-center status pill with clickable red **STOP** button (turns **amber** when paused, flashes **red** on brake). Works over **Chrome Remote Desktop / AnyDesk / TeamViewer / RDP** by default (briefly hides during captures so screenshots/OCR stay 100% clean; optional `excludeFromCapture: true` for local-only monitors).
  - **Triple-Tap `ESC` Emergency Brake + Remote-Desktop Support:** Hardware-level `WH_KEYBOARD_LL` hook (`Stopwatch` rollover-safe, 750 ms window) + tagged agent `SendInput` (`dwExtraInfo = 0x43555345`) so **Triple-ESC** and **Human Auto-Yield** work both locally and over Remote Desktop. After an Emergency Brake, a 45 s on-screen **Resume / Keep stopped** dialog prevents the AI from silently overriding your brake.
  - **Continuous Human-Input Auto-Yield:** Moving the mouse (>45 px), clicking, or pressing a key during active input, `desktop_wait`, or the 4 s linger window between turns immediately pauses automation and yields control back to you.
  - **Per-Task App Scope & Distraction Guard:** Optionally lock automation to specific app process(es) (`scopeMode: "app"`). Benign update reminders can auto-postpone (`auto_postpone`), while unknown/error/security popups pause and ask you first.
- **Muscle Memory & Redacted Flight Recorder (`desktop_memory`):**
  - Parameterized reusable macros (`macros.json` using `{{variable}}` placeholders — refuses storing hardcoded `sensitive: true` passwords!) with `optional: true` and `fallback` step resilience.
  - Auto-redacted rolling audit log (`audit.jsonl`) with unrolled `desktop_batch` pattern detection (`suggest`).

---

## Quick Install (Antigravity Plugin — Windows 10/11 x64)

1. Download and unzip the latest release (or clone this repo).
2. Double-click **`INSTALL.bat`** (or run `powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1`).
   - Copies the plugin to `%USERPROFILE%\.gemini\config\plugins\computer-use\`.
   - Compiles `bin\computer-use.exe` natively using Windows' built-in `.NET Framework 4.8` compiler (`csc.exe`).
   - Generates `mcp_config.json` automatically and runs a quick self-check.
3. Restart Antigravity (or toggle **Computer Use** in **Customizations → Installed**).

To uninstall:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall
```

---

## Using with Claude Desktop, Claude Code, Cursor, or Codex CLI

Build once with `.\build.ps1`, then add `computer-use.exe --mcp` to your MCP config (e.g., `claude_desktop_config.json`):

```json
{
  "mcpServers": {
    "computer-use-desktop": {
      "command": "C:\\path\\to\\computer-use\\bin\\computer-use.exe",
      "args": ["--mcp"]
    }
  }
}
```

You can also run it directly from any terminal/agent as a JSON CLI:
```powershell
.\bin\computer-use.exe info
.\bin\computer-use.exe ocr --query "Login"
.\bin\computer-use.exe clipboard copy_from --x 500 --y 400
```

---

## 18 MCP Tools Included

`desktop_info`, `desktop_safety`, `desktop_memory`, `desktop_windows`, `desktop_ocr`, `desktop_click_text`, `desktop_ui_tree`, `desktop_click_element`, `desktop_click`, `desktop_type`, `desktop_hotkey`, `desktop_move_drag`, `desktop_scroll`, `desktop_clipboard`, `desktop_wait`, `desktop_screenshot`, `desktop_launch_and_wait`, `desktop_batch`.

See [skills/computer-use/SKILL.md](skills/computer-use/SKILL.md) and [skills/computer-use/references/cli-reference.md](skills/computer-use/references/cli-reference.md) for full parameter documentation.

---

## Notes

- **Elevated (Administrator) apps:** Windows UIPI blocks synthetic input from standard-privilege processes into elevated windows. To automate an elevated desktop app, run your MCP host as Administrator.
- **Multilingual OCR:** Uses Windows' built-in OCR language packs (`desktop_info` lists installed `ocrLanguages`). Install additional language packs in Windows Settings → Time & Language to enable OCR for other languages.

## License

MIT — see [LICENSE](LICENSE).
