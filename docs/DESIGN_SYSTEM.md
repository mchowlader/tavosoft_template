# TavoSoft Design System — "Crisp Slate & Emerald" (Anti-AI-Slop Standard)

**Status:** LOCKED for `TavoSoft.Platform` Core Template & Client Projects  
**Stylesheet Source of Truth:** `src/App/Styles/input.css` (compiled to `src/App/wwwroot/css/app.css`, including `@media print` report/invoice utilities)  
**Shared UI Kit:** `src/App/Common/Ui/`  
**Layouts:** `src/App/Views/Shared/`

---

## 1. Originality & IP-Safety Guarantee

This design system is an original TavoSoft specification designed to be 100% legally clean and distinct from third-party brands and generic AI-generated templates:

- **Zero Third-Party Brand/Token Copying:** All CSS custom properties use TavoSoft's `--ts-*` namespace and `.ts-*` component classes. Do NOT copy proprietary brand color palettes, trademarked layout structures, or external component library stylesheets.
- **Zero Commercial/Proprietary Fonts or External CDNs:** Uses native system UI typography with Bengali fallback (`ui-sans-serif, system-ui, -apple-system, "Segoe UI", Roboto, "Noto Sans Bengali", "Hind Siliguri", sans-serif`). Zero Google Fonts or external CDN links (strictly CSP-safe and offline-resilient).
- **Single Owned Monochrome SVG Icon Kit:** All UI icons live exclusively in `src/App/Common/Ui/_Icon.cshtml` using uniform `stroke-width="1.75"` minimalist line paths. Never embed raw `<svg>` tags in feature views or copy third-party branded icon packs.

---

## 2. "Graphite & Paper" Color Tokens

Warm neutral paper surfaces paired with deep graphite ink, crisp `1px` borders, and restrained muted-teal interactive accents — intentionally avoiding generic AI blue (`#2563EB`) and purple/indigo gradients.

| Token | Value | Purpose |
| :--- | :--- | :--- |
| `--ts-canvas` | `#F7F7F6` | Page background canvas (warm paper off-white) |
| `--ts-surface` | `#FFFFFF` | Card, modal, table, top-bar, and input surface |
| `--ts-surface-muted` | `#F1F1EF` | Table headers, disabled inputs, subtle inset blocks |
| `--ts-border` | `#E2E2DF` | Default 1px structural borders & table dividers |
| `--ts-border-strong` | `#C9C9C4` | Input borders and interactive card hover borders |
| `--ts-text` | `#161615` | Primary ink text (high contrast >= 14:1 on white) |
| `--ts-text-muted` | `#575753` | Secondary labels, captions, table metadata (>= 6.5:1) |
| `--ts-primary` | `#18181B` | Primary CTA background (Graphite) |
| `--ts-primary-hover` | `#2E2E32` | Primary CTA hover |
| `--ts-primary-active` | `#09090B` | Primary CTA active/pressed |
| `--ts-primary-fg` | `#FFFFFF` | Primary CTA text |
| `--ts-primary-ring` | `rgba(24, 24, 27, 0.22)` | Focus ring for primary controls & inputs |
| `--ts-accent` | `#0F6B5F` | Text links, active bottom-nav/sidebar icon accent |
| `--ts-accent-hover` | `#0B5249` | Link hover state |
| `--ts-accent-soft` | `rgba(15, 107, 95, 0.10)` | Subtle accent highlight background |
| `--ts-sidebar-bg` | `#F2F2F0` | Light neutral desktop sidebar & mobile drawer |
| `--ts-sidebar-border` | `#E2E2DF` | Sidebar/drawer border |
| `--ts-sidebar-text` | `#444440` | Sidebar default link ink |
| `--ts-sidebar-hover-bg` | `#E8E8E4` | Sidebar item hover surface |
| `--ts-sidebar-active-bg` | `#FFFFFF` | Active sidebar item surface |
| `--ts-sidebar-active-border` | `#DCDCD7` | Active sidebar item 1px border |
| `--ts-sidebar-active-text` | `#161615` | Active sidebar item ink |
| `--ts-nav-bg` | `#E3EEEB` | Soft muted-teal tint for mobile bottom navigation bar |
| `--ts-nav-border` | `#BCD3CE` | Mobile bottom navigation top border |
| `--ts-nav-text` | `#3A5A54` | Mobile bottom navigation default icon/label ink |
| `--ts-nav-active-text` | `#0B5249` | Mobile bottom navigation active item ink |
| `--ts-nav-active-bg` | `rgba(255, 255, 255, 0.7)` | Mobile bottom navigation active tab pill surface |

### Semantic Status Colors (Data Badges & Alerts ONLY)
- **Success:** Emerald tint (`bg-emerald-50 text-emerald-800 ring-1 ring-inset ring-emerald-200`)
- **Warning:** Amber tint (`bg-amber-50 text-amber-900 ring-1 ring-inset ring-amber-200`)
- **Danger:** Crimson tint (`bg-red-50 text-red-800 ring-1 ring-inset ring-red-200`; danger buttons use `bg-red-700 hover:bg-red-800`)
- **Neutral:** Muted stone tint (`bg-[var(--ts-surface-muted)] text-[var(--ts-text-muted)] ring-1 ring-inset ring-[var(--ts-border)]`)

### Client Re-Branding Rule
When customizing `TavoSoft.Platform` for a specific client project, override ONLY `--ts-primary*` and `--ts-accent*` in `src/App/Styles/input.css` (and `wwwroot/manifest.webmanifest` if needed). Never scatter hardcoded hex or Tailwind color utilities across feature views.

---

## 3. Geometry, Density & Typography

- **Sharp Corporate Radii:**
  - Cards, tables, modals (desktop), fieldsets, and alert banners: `rounded-lg` (`8px`).
  - Buttons, inputs, selects, textareas, checkboxes, nav items, and badges: `rounded-md` (`6px`).
  - Mobile `<dialog>` bottom-sheets: `border-radius: 1rem 1rem 0 0` on `< 640px`, `0.5rem` (`8px`) on `>= 640px`.
  - **BANNED:** `rounded-2xl` and `rounded-3xl`.
- **1px Borders Over Heavy Shadows:** Use crisp `1px` borders (`--ts-border`) with minimal shadow (`0 1px 2px rgba(22, 22, 21, 0.04)` on cards).
- **Tabular Figures (`.ts-num`):** Apply `ts-num` (`font-variant-numeric: tabular-nums`) to all KPI counts, pagination totals, display orders, dates, and timestamps.
- **Bengali + English Legibility:** Keep `"Noto Sans Bengali", "Hind Siliguri"` in the base font stack and verify both languages render cleanly without clipping.

---

## 4. Mobile-App-Feel Ergonomics (Mandatory)

- **Zero Horizontal Overflow:** Verified at `360px`, `375px`, `390px`, `430px`, `768px`, and `1280px`.
- **Touch Targets:** Minimum `44x44px` (`min-h-[44px] min-w-[44px]`) on every button, link CTA, nav item, checkbox label, and icon action.
- **No iOS Auto-Zoom:** All `.ts-input`, `.ts-select`, and `.ts-textarea` controls use `text-base` (`16px`).
- **Card-First Mobile Lists:** Tables use `.ts-table-wrap` (`hidden md:block`) on desktop and touch-friendly `.ts-card` stacks (`md:hidden`) on mobile.
- **Navigation Shell:** Light fixed top bar + light slide-over drawer + muted-teal tinted bottom nav bar (`--ts-nav-*`) on `< lg`, collapsible desktop sidebar (full `16rem` or collapsed `4.5rem` icon rail, persisted via `ts_sidebar` cookie) + crisp top bar on `>= lg`.

---

## 5. Copywriting Discipline (Zero AI Filler)

- **No Filler Subtitles:** Never add marketing fluff, instructional filler, or developer/architecture jargon (e.g., *"Golden reference CRUD slice..."*, *"optimistic concurrency"*, *"dual-side validation"*) in user-facing headers or descriptions.
- **Data-Only Subtitles:** Pass `Subtitle: null` (default) to `_PageHeader` unless showing factual record identifiers (e.g., user email on role assignment, `RequestId` on error log detail).
- **Concise Labels:** Keep headings, buttons, and empty states direct and factual.

---

## 6. Automated Anti-AI-Slop Ban List (Test-Enforced)

`ArchitectureBoundaryTests.RazorViews_MustEnforceTavoSoftAntiSlopDesignStandard` enforces the following rules on every `.cshtml` file in `src/App/Views/` and `src/App/Common/Ui/`:

1. **NO default AI blue/purple/sky classes:** Forbidden utilities matching `(bg|text|border|ring|from|to|via|accent)-(blue|indigo|purple|violet|sky|fuchsia|pink)-<shade>`. Use `--ts-*` tokens / `.ts-link` / `.ts-checkbox` instead.
2. **NO bloated radii:** Forbidden `rounded-2xl` and `rounded-3xl`.
3. **NO raw `<svg>` inside `src/App/Views/`:** All SVG icons must be rendered via `<partial name="_Icon" model="..." />` from `src/App/Common/Ui/_Icon.cshtml`.
4. **NO Unicode emojis:** Zero emoji characters anywhere in UI markup.
5. **NO inline scripts, inline `style="..."` attributes, or `hx-on:*`:** Enforced alongside strict CSP tests.
