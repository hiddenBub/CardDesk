# CardDesk

CardDesk is a Windows desktop launcher that organizes applications into persistent cards with card focus, recent-app switching, drag-resizable layouts, and touchpad edge gestures.

## License

CardDesk is source-available under the **CardDesk No-Anthropic / No-Claude Source License 1.0** (see [LICENSE](LICENSE) and the Chinese reference [LICENSE.zh-CN.md](LICENSE.zh-CN.md)). It is **not** an OSI-approved open-source license. Anthropic PBC, its affiliates, Claude/Claude Code/Claude API, and any product, model, agent, or cloud-hosted AI coding system owned or operated by Anthropic are prohibited from using, copying, modifying, distributing, training on, evaluating, or otherwise exploiting this software without prior written permission from the copyright holder. EdgeGlide retains its own MIT license.

## Repository layout

- `card-desktop/` — Windows WPF card desktop application, its .NET project, docs and tests.
- `edge-glide/` — EdgeGlide touchpad edge-gesture helper source (see its own README and license for upstream attribution).

Build artifacts, local runtime settings, logs and generated files are intentionally not tracked. The terminal-host prototype is local-only and is not part of this upload. The repository preserves the source directory layout; unarchive generated upload packages are not part of the repository.

## Build

Requirements: Windows, .NET 8 SDK with Windows desktop workload.

```powershell
dotnet build card-desktop\CardDesk.csproj -c Release
dotnet run --project card-desktop\tests\CardDeskRuleTests\CardDeskRuleTests.csproj -c Release
```

See `card-desktop/README.md` for historical implementation notes, `card-desktop/docs/README.md` for the current architecture/lifecycle audit and gaps (window takeover, close lifecycle, visibility/restore, market comparison, acceptance roadmap), and `card-desktop/tests/CARD-DESK-TEST-CASES.md` for recorded test cases. The audit distinguishes implemented code, historical verification, unverified changes, and closed-loop gaps; closing/restore is covered by the unified close transaction, crash-recovery snapshot and uninstaller restore flow (see card-desktop/tests/reliability-m1.md and delivery-m5.md). EdgeGlide retains its MIT license in `edge-glide/LICENSE` and `card-desktop/assets/EdgeGlide-LICENSE.txt`.

## Package, install and CI

CardDesk 1.4.2 ships with a per-user installer/uninstaller (no administrator rights required):

```powershell
powershell -ExecutionPolicy Bypass -File card-desktop\packaging\Build-Package.ps1
powershell -ExecutionPolicy Bypass -File card-desktop\packaging\Test-PackageInstall.ps1 -ZipPath artifacts\CardDesk-1.4.2-win-x64.zip
```

- Output: `artifacts\CardDesk-1.4.2-win-x64\` (scripts + `app\` payload) and `artifacts\CardDesk-1.4.2-win-x64.zip` (framework-dependent; requires the .NET 8 Desktop Runtime).
- Install with `Install-CardDesk.cmd` / `Install-CardDesk.ps1`; uninstall from Windows "Apps & features", or with `Uninstall-CardDesk.cmd`. Installing/upgrading updates current-user autostart, Start Menu shortcut and uninstall registration; uninstalling first lets CardDesk exit normally so hosted windows and the taskbar are restored, then removes program files while keeping `%LOCALAPPDATA%\CardDesk` user data unless `-RemoveUserData` is passed.
- `.github/workflows/ci.yml` builds with warnings as errors, runs the 121 rule tests, checks the `asInvoker` manifest, builds the package, runs the sandbox installer smoke test and uploads the package ZIP as an artifact.
- Details: `card-desktop/docs/09-delivery-and-security.md`; current verification record: `card-desktop/tests/instant-ui-1.4.2.md`; earlier delivery record: `card-desktop/tests/delivery-m5.md`.
- CardDesk 1.3.0 adds configurable global hotkeys (card/page switching, app switch, presets, settings and exit) in Settings → 全局快捷键; defaults and verification are documented in `card-desktop/tests/hotkeys-1.3.md`.
- CardDesk 1.3.1 slows the app catalog wheel to exactly one row per notch (previously the unhandled Preview/MouseWheel handlers plus the default ScrollViewer step could jump a whole page in one notch); see `card-desktop/tests/catalog-scroll-1.3.1.md`.
- CardDesk 1.3.2 stops unrelated missing windows from holding app switches, removals and mode switches for the 15 s launch-wait deadline, and preserves a user-selected top app on the central desktop-pet card across restarts; see `card-desktop/tests/app-switch-latency-1.3.2.md`.
- CardDesk 1.3.3 lets an app move between cards: click **+** on the destination card and choose an app marked `从卡片 N 移入` (apps owned by other cards are otherwise disabled); each card keeps its 3-app limit and the resident desktop pet stays pinned to the centre card. See `card-desktop/tests/app-move-1.3.3.md`.
- CardDesk 1.3.4 adds drag-to-move: drag a card's active app icon from its header onto another visible card on the same page; the full/red-highlight and duplicate 3-app limit rules still apply. The redundant header "切换应用" button was removed because it opened the same full picker as "+"; the remaining list (bound-app switch), + (add/move/search) and close buttons are distinct. See `card-desktop/tests/drag-move-1.3.4.md`.
- CardDesk 1.3.5 fixes the desktop pet in focused/expanded view: when C1 or C3 is expanded, the pet peeks from the top centre of the full-width card using the `top.png` peek (same as C2), instead of remaining at the old three-column side-edge position. Detail mode also hides the stale peek overlay. See `card-desktop/tests/pet-focus-peek-1.3.5.md`.
- CardDesk 1.4.2 makes the dark/light theme and Simplified Chinese/English switch take effect immediately on **Save and apply**, without restarting CardDesk or restarting hosted apps; it also retains the 1.4.1 WeChat audio spectrum-fusion classifier. Voice detection is still an audio heuristic, not a WeChat API, and has not been validated against a real WeChat call; see `card-desktop/tests/instant-ui-1.4.2.md`.
