# UI Polish Independent Review

## Summary
Reviewed `src/SarifDesk.Web/Components/` and `src/SarifDesk.Web/wwwroot/app.css`.
No `MarkupString` or `Html.Raw` usage found; untrusted SARIF URIs are routed through `SafeLink.razor` (`http`/`https` only, no `UserInfo`). `dotnet build --no-restore -m:1` succeeded with 0 warnings and 0 errors. All checked light/dark colour pairs exceed 4.5:1 text contrast, and `@media (prefers-reduced-motion: reduce)` disables transitions.

## Findings

### Minor
1. **`src/SarifDesk.Web/Components/Pages/Finding.razor:158-171`**
   - What happens: Private method `FormatLocation` is unused after `PathLocation` replaced inline formatting.
   - What should happen: No dead code in components.
   - Smallest fix: Remove `FormatLocation` from `Finding.razor`.

2. **`src/SarifDesk.Web/Components/Shared/TrendChart.razor:68-86`**
   - What happens: The trend data `<table>` uses `class="findings-table"` without `data-table`, its `<td>` cells lack `data-label` attributes, and its numeric columns (`Open`, `New`, `Fixed`) lack `class="num-col"`.
   - What should happen: Consistent tabular-nums alignment on numeric columns and consistent table styling.
   - Smallest fix: Add `data-table` to `<table>` and `class="num-col"` to the `Open`, `New`, and `Fixed` `<th>`/`<td>` elements (and `data-label` if keeping mobile card layout).

3. **`src/SarifDesk.Web/wwwroot/app.css:752-759`**
   - What happens: On mobile (`@media (max-width: 40rem)`), `.filter-details > summary` and `.trend-table-details summary` do not have `min-height: 44px` enforced unlike `.btn`, `.nav-link`, and form inputs.
   - What should happen: Interactive `<summary>` toggles should meet the 44 px touch target height on phones.
   - Smallest fix: Add `.filter-details > summary, .trend-table-details summary` to the `min-height: 44px` selector list in `@media (max-width: 40rem)`.

## Unverified
- `git log` / `git show` (`.git` is not accessible in this sandbox).
- `dotnet test tests/SarifDesk.Core.Tests` (blocked by read-only `~/.nuget/NuGet/NuGet.Config` during implicit restore).
- `SarifDesk.Web.Tests` integration tests (Docker unavailable in sandbox).
- Live browser rendering at 360 px, 768 px, and 1440 px.

## Second look

Verdict: PASS

### Previous findings verified
1. `src/SarifDesk.Web/Components/Pages/Finding.razor:140-159`: Unused `FormatLocation` method has been removed.
2. `src/SarifDesk.Web/Components/Shared/TrendChart.razor:81-99`: Trend table now uses `class="data-table findings-table"`, `class="num-col"` on `Open`/`New`/`Fixed` `<th>`/`<td>`, and `data-label` on all `<td>` cells.
3. `src/SarifDesk.Web/wwwroot/app.css:824-834`: `.filter-details > summary` and `.trend-table-details summary` now have `min-height: 44px` inside `@media (max-width: 40rem)`.

### Security, contrast, layout, and tests
- **SARIF encoding & links**: `rg` across `src/SarifDesk.Web/Components/` confirms 0 `MarkupString` or `Html.Raw` usages; all external SARIF `href`s route through `SafeLink.razor:3` (`http`/`https` only).
- **Contrast**: Light (`#111827`/`#4b5563` on `#ffffff`/`#f9fafb`, `#ffffff` on `#1d4ed8`) and dark (`#f1f5f9`/`#94a3b8` on `#0f172a`/`#1e293b`, `#0f172a` on `#60a5fa`) normal and hover (`--surface-hover`) pairs exceed 4.5:1. No disabled/opacity-dimmed text states found.
- **Order & controls**: Mobile `@media (max-width: 40rem)` stacks table rows as cards with `.cell-title { order: -1; }`; controls use visible labels or `aria-label` (e.g., `Trend data table`, `Breadcrumb`).
- **Tests**: `TrendChartTests`, `ProjectPagesTests`, `FindingAndDiffPagesTests`, and `LoginTests` assert specific HTML/CSS/status outcomes rather than tautologies.
- **Unverified**: `dotnet test` (blocked by NuGet/Docker in sandbox), live browser rendering. `dotnet build --no-restore -m:1` succeeded (0 warnings, 0 errors).
