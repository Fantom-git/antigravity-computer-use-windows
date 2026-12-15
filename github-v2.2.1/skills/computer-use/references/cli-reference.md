# Computer Use CLI & Tool Reference (v2.0)

Executable path:
`%USERPROFILE%\.gemini\config\plugins\computer-use\bin\computer-use.exe`

Rebuild from source (if `src\*.cs` is edited):
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:USERPROFILE\.gemini\config\plugins\computer-use\build.ps1"
```

## CLI Subcommands

All CLI commands print single-line JSON to `stdout` (`ok: true` on success, `ok: false` + `error` on failure with exit code `1`).

| Command | Purpose | Key Options |
| :--- | :--- | :--- |
| `info` | Screen dimensions, monitors, DPI mode, cursor, active window | *(none)* |
| `safety` | Inspect/configure safety brake, app scope, distraction policy | `status\|reset`, `--scope app\|desktop`, `--policy auto_postpone\|ask\|ignore` |
| `memory` | Inspect Muscle Memory shortcuts & Flight Recorder patterns | `list\|suggest\|history\|delete`, `--name str`, `--limit 30`, `--min-occurrences 2` |
| `ocr` | Fast native Windows OCR returning exact pixel coords | `--hwnd N \| --title str`, `--x N --y N --width N --height N`, `--query str`, `--words`, `--max-results 150` |
| `click-text` | Locate text via Windows OCR and click it (or at an offset) | `--text str`, `--hwnd N \| --title str`, `--occurrence 1`, `--offset-x 0`, `--offset-y 0`, `--button left`, `--clicks 1`, `--no-focus` |
| `screenshot` | Capture desktop/monitor/region/window | `--out <path>`, `--som`, `--grid`, `--grid-step 100`, `--monitor 0`, `--x N --y N --width N --height N`, `--hwnd N \| --title str`, `--max-width 1600`, `--format jpeg\|png`, `--quality 75`, `--no-cursor` |
| `ui-tree` | Offscreen-pruned CacheRequest UI Automation tree | `--hwnd N \| --title str`, `--query str`, `--all`, `--max-depth 8`, `--max-elements 100`, `--timeout-ms 2000` |
| `launch-and-wait` | Launch/reuse app, wait for window, focus, UIA/OCR inspect | `--program path`, `--working-dir dir`, `--title str`, `--args str`, `--timeout-ms 15000`, `--settle-ms 400`, `--query str`, `--ocr-query str`, `--no-reuse`, `--no-focus` |
| `click` | Mouse click at physical coords or current pos | `--x N --y N`, `--button left\|right\|middle`, `--clicks 1\|2\|3`, `--modifiers ctrl,shift` |
| `click-element` | Click/invoke UIA element by SoM ID or properties | `--id N`, `--name str`, `--automation-id str`, `--control-type str`, `--hwnd N \| --title str`, `--invoke`, `--button left`, `--clicks 1` |
| `move` | Move mouse cursor | `--x N --y N` |
| `drag` | Smooth mouse drag | `--from-x N --from-y N --to-x N --to-y N`, `--button left`, `--steps 15`, `--duration-ms 250` |
| `scroll` | Mouse wheel vertical/horizontal | `--x N --y N`, `--delta-y N`, `--delta-x N` |
| `type` | Batched Unicode text typing | `--text "..."`, `--x N --y N`, `--clear`, `--enter`, `--delay-ms 0` |
| `hotkey` | Send key chord | `--keys "ctrl+shift+esc"`, `--repeat 1`, `--delay-ms 30` |
| `windows` | Manage windows or launch apps | `list\|focus\|minimize\|maximize\|restore\|move_resize\|close\|launch`, `--hwnd N \| --title str \| --process str`, `--x N --y N --width N --height N`, `--program path --args str` |
| `clipboard` | Read/write/clear text clipboard | `get\|set\|clear`, `--text "..."` |
| `wait` | Sleep or event-wait (window, OCR text, UIA, change/stable) | `--ms 500`, `--title str`, `--process str`, `--text str`, `--element str`, `--change`, `--stable`, `--stable-ms 400`, `--poll-ms 150`, `--timeout-ms 10000` |

## Muscle Memory Storage

- Macros: `%USERPROFILE%\.gemini\config\plugins\computer-use\muscle-memory\macros.json` (parameterized with `{{var}}`; no plaintext passwords)
- Flight Recorder log: `%USERPROFILE%\.gemini\config\plugins\computer-use\muscle-memory\audit.jsonl` (auto-redacted, rolling 400 entries)
