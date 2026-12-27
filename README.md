# CardDesk

CardDesk is a Windows desktop launcher that organizes applications into persistent cards with card focus, recent-app switching, drag-resizable layouts, and touchpad edge gestures.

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

See `card-desktop/README.md` for historical implementation notes, `card-desktop/docs/README.md` for the current architecture/lifecycle audit and gaps (window takeover, close lifecycle, visibility/restore, market comparison, acceptance roadmap), and `card-desktop/tests/CARD-DESK-TEST-CASES.md` for recorded test cases. The audit distinguishes implemented code, historical verification, unverified changes, and closed-loop gaps; closing/restore is not yet a completed loop. EdgeGlide retains its MIT license in `edge-glide/LICENSE` and `card-desktop/assets/EdgeGlide-LICENSE.txt`.
