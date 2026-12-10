---
name: Finance Management Console (FMC)
description: A financial dashboard with translucent panels, a monospace font for numbers, and a clean indigo accent.
colors:
  primary: "#3f51b5"
  primary-dark: "#90CAF9"
  secondary: "#CE93D8"
  tertiary: "#A5D6A7"
  info: "#81D4FA"
  success: "#A5D6A7"
  warning: "#FFE082"
  error: "#EF9A9A"
  nav-accent: "#b8860b"
  background: "#f5f7fa"
  background-dark: "#121212"
  surface: "#ffffff"
  surface-dark: "#1e1e1e"
  text-primary: "rgba(0,0,0,0.87)"
  text-primary-dark: "#e0e0e0"
  text-secondary: "rgba(0,0,0,0.6)"
  text-secondary-dark: "#9e9e9e"
  divider: "rgba(0,0,0,0.08)"
  divider-dark: "rgba(224,224,224,0.12)"
typography:
  display:
    fontFamily: "'Outfit', 'Inter', system-ui, sans-serif"
    fontWeight: 900
    letterSpacing: "-0.02em"
  headline:
    fontFamily: "'Outfit', 'Inter', system-ui, sans-serif"
    fontWeight: 900
    letterSpacing: "-0.01em"
  title:
    fontFamily: "Roboto, 'Helvetica Neue', Arial, sans-serif"
    fontWeight: 700
  body:
    fontFamily: "Roboto, 'Helvetica Neue', Arial, sans-serif"
    fontWeight: 400
    lineHeight: 1.5
  label:
    fontFamily: "Roboto, 'Helvetica Neue', Arial, sans-serif"
    fontWeight: 700
    letterSpacing: "0.02em"
  mono:
    fontFamily: "'Roboto Mono', monospace"
    fontWeight: 700
rounded:
  sm: "8px"
  md: "12px"
  lg: "20px"
  pill: "100px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "16px"
  lg: "24px"
components:
  button-primary:
    backgroundColor: "{colors.primary}"
    textColor: "#ffffff"
    rounded: "{rounded.sm}"
    padding: "12px 20px"
  card:
    backgroundColor: "{colors.surface}"
    rounded: "{rounded.lg}"
    padding: "16px 24px"
  status-badge-success:
    backgroundColor: "rgba(165,214,167,0.12)"
    textColor: "{colors.success}"
    rounded: "{rounded.sm}"
    padding: "4px 12px"
---

# Design System: Finance Management Console (FMC)

## Overview

**Creative North Star: "The Glass Vault"**

FMC is a financial dashboard with a glass look: translucent panels sit over a dark (`#121212`) or light (`#f5f7fa`) background, and every number uses a monospace font. The style is precise and technical — the data is the focus, and the interface stays quiet and consistent.

The dashboard is built for long auditing sessions, so it is dense but easy to scan. Text weight and the monospace font do more of the work than color. Panels use blur and light borders for depth, not heavy shadows. Color is used sparingly and only for meaning.

**Key characteristics:**
- Translucent panels with blur, on dark or light backgrounds.
- Numbers and IDs in a monospace font (Roboto Mono); labels and prose in a sans-serif (Roboto).
- One main accent color (indigo/blue), used sparingly.
- Status colors (success/warning/error) shown as soft, tinted badges.

## Colors

The palette is calm. One accent color does the work. Light mode is a light gray and white; dark mode is near-black with softer pastel accents.

### Primary
- **Ledger Indigo** (`#3f51b5`): the light-mode primary. Used for primary buttons, active nav, focus rings, and the brand accent bar.
- **Audit Blue** (`#90CAF9`): the dark-mode primary. Same roles, adjusted to stay readable on dark.

### Secondary
- **Soft Orchid** (`#CE93D8`): dark-mode secondary, for minor accents and highlights.

### Tertiary
- **Mint** (`#A5D6A7`): dark-mode tertiary and success (positive/credit).

### Neutral
- **Slate** (`#f5f7fa`): light background.
- **Near-black** (`#121212`): dark background.
- **White** (`#ffffff`) / **Panel** (`#1e1e1e`): surfaces.
- **Text** (`rgba(0,0,0,0.87)` light / `#e0e0e0` dark): primary text.
- **Muted text** (`rgba(0,0,0,0.6)` light / `#9e9e9e` dark): secondary text.
- **Border** (`rgba(0,0,0,0.08)` light / `rgba(224,224,224,0.12)` dark): dividers and borders.

### Status (dark values)
- **Success / Credit** (`#A5D6A7`), **Warning / Pending** (`#FFE082`), **Error / Debit** (`#EF9A9A`), **Info** (`#81D4FA`).

### Rules
**One accent rule.** Use the indigo/blue primary on at most 10% of a screen. If it is everywhere, it stops meaning anything.

**Nav gold rule.** Gold (`#b8860b`) is only for navigation (active/hover nav items and their left bar). It is not used anywhere else.

## Typography

**Display font:** Outfit (fallback Inter, system-ui) — page titles and section headings.
**Body font:** Roboto (fallback Helvetica Neue, Arial) — the MudBlazor default, for all UI and prose.
**Mono font:** Roboto Mono — for all numbers, account numbers, IPs, timestamps, and IDs.

**Character:** a clean sans-serif for text, plus a monospace for anything that is data.

### Hierarchy
- **Display** (900, Outfit, ~2rem+, `-0.02em`): page titles.
- **Headline** (900, Outfit, `-0.01em`): section and card titles.
- **Title** (700, Roboto): widget and dialog titles.
- **Body** (400, Roboto, `1.5` line height): prose and table text.
- **Label** (700, Roboto, `0.02em`): field labels and small tags.
- **Mono** (800–950, Roboto Mono): amounts, balances, numbers, IDs, and captions.

### Rules
**Data in mono rule.** Numbers, IDs, and timestamps are always in Roboto Mono. Prose and labels are sans-serif.

## Layout

A 12-column MudBlazor grid with a left drawer (app bar + nav) and a wide content container. Each page has a header (accent bar + title) above a single panel that holds the filters and the data table. At `960px` the header/filter rows stack; at `600px` the table becomes a stacked card list (with horizontal scroll).

Spacing uses a 4px rhythm (`4 / 8 / 16 / 24`). Cards pad `16px 24px` (down to `8px 12px` on mobile). Density is high; the table should feel like a ledger, not a grid of cards.

## Elevation & Depth

This system uses blur and layering, not drop shadows, for depth. Surfaces are flat at rest. Blur (`backdrop-filter: blur(20px) saturate(180%)`) appears on the main panel and dialogs. Hover uses a left accent bar and a small shift, not a floating shadow.

### Shadows
- **ambient-low** (`0 12px 40px rgba(0,0,0,0.06)` light / `0 8px 32px rgba(0,0,0,0.4)` dark): the one resting shadow under the main panel.
- **hover-glow** (`0 10px 25px rgba(63,81,181,0.1)`): hover on rows and cards.

### Rules
**Flat by default.** Surfaces are flat at rest. Blur and shadow only appear on state (main panel, dialogs, hover).

## Shapes

Corners are rounded but not soft. Cards use `20px`; controls and badges use `8px`; the search field is the only full pill (`100px`). Thin borders separate regions. Each page header opens with a slim accent bar (`6px × 54px`), and each ledger row has a `3px` colored bar (green = credit, red = debit).

## Components

### Buttons
- **Shape:** `8px` radius.
- **Primary:** indigo/blue fill, white text, `12px 20px`, weight 700, `0.03em` letter-spacing.
- **Hover/Focus:** small lift (`translateY(-2px)`) with a soft glow; focus shows a tinted ring.
- **Toolbar buttons:** translucent with a thin border; they tint green (Excel) or red (PDF) on hover.

### Status badges
- **Style:** soft tinted fill (12% alpha) with a matching border and text.
- **State:** success/approved = green; pending = amber; error/rejected = red. Uppercase, `0.65rem`, weight 900.

### Cards
- **Corner:** `20px` (main), `12px` (cards, tooltips, dialogs).
- **Background:** translucent — `rgba(241,245,249,0.6)` light / `rgba(18,18,22,0.75)` dark.
- **Border:** 1px thin divider.
- **Padding:** `16px 24px`.

### Inputs
- **Style:** the search field is a pill (`100px`) with a `1.5px` tinted border; date inputs are transparent monospace fields.
- **Focus:** the pill border brightens to full primary and adds a `4px` soft ring.
- **Error/disabled:** muted; the status color is carried by the text.

### Navigation
- A left drawer (surface color) with small uppercase group labels ("CORE SUITE", "ADMINISTRATION") at 40% opacity.
- **Nav link:** `0.78rem`, weight 600, secondary text, `8px` radius, `10px` side margin.
- **Active:** gold text with a `3px` gold left bar and a fading gold fill. **Hover:** 8% gold tint. Gold appears only here.
- The app bar holds the theme toggle, notification bell, and account menu.

### KPI tiles
- **Shape:** `20px` radius, `24px` padding, translucent surface.
- **Label:** uppercase `0.65rem`, weight 900, `0.1em` letter-spacing, 50% opacity.
- **Value:** monospace, weight 900–950 — the number is the focus.
- **Decoration:** a large faint icon (5rem, 5% opacity, `-10deg`) in the corner, plus a `4px` status bar along the bottom.
- **Hover:** small lift (`translateY(-4px)`).

### Dialogs
- **Shape:** `28px` radius, translucent (`blur(32px)`), `rgba(12,12,16,0.78)` dark / `rgba(255,255,255,0.65)` light.
- **Border:** a 1px gradient edge (brighter top-left).
- Overlay is a fixed `rgba(0,0,0,0.3)` scrim.

### Row tooltip
A floating readout (`320px`, `12px` radius, blur) shown on row hover. Header is uppercase and color-coded; values are monospace; a thin footer closes the block.

### Notification popover
- **Trigger:** a `44px` bell button with a red count badge.
- **Panel:** `360px` translucent card (`12px` radius), a header, and four tabs.
- **Tab:** `0.8rem` secondary text; active tab gets primary color and a `2px` underline.
- **Item:** a nested card (`12px` radius, `16px` padding) with metadata, title, body, and an action row.

### Account menu
- **Trigger:** avatar + name pill (`14px` radius), primary glow on the avatar.
- **Panel:** `320px` translucent dropdown (`18px` radius), a header with the org tag and role dot, then action rows.
- **Action rows:** `12px` radius, `12px 16px` padding; hover tints primary and slides right. The "Log out" action uses red.

### Audit table row
- **Layout:** a `3px` colored bar (green/red/blue/gray) marks the row kind; metadata (IDs, IPs, timestamps) is monospace.
- **Interaction:** hover scales content `1.05×` and surfaces the row tooltip.

## Do's and Don'ts

### Do:
- **Do** set numbers, IDs, IPs, and timestamps in Roboto Mono.
- **Do** use the indigo/blue primary sparingly (≤10% of a screen).
- **Do** show status with tinted badges, not solid fills.
- **Do** use blur for the main panel and dialogs; keep resting surfaces flat.
- **Do** mark credit/debit rows with the `3px` bar (green/red).

### Don't:
- **Don't** use drop shadows as the main depth cue.
- **Don't** set financial data in the sans-serif font.
- **Don't** add accent colors beyond indigo/blue + gold + the status colors.
- **Don't** shrink padding below the 4px rhythm.
- **Don't** hardcode light colors on theme surfaces — use `html.dark` / `html:not(.dark)` and `var(--mud-palette-*)`.
