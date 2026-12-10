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

<!-- impeccable:design-map -->
Name: Finance Management Console (FMC)
Colors: primary: primary #3f51b5; neutral: background-dark #121212; accent: nav-accent #b8860b; semantic: success #A5D6A7; primary: primary-dark #90CAF9; neutral: surface-dark #1e1e1e (+2 more in the sidecar)
Fonts: Outfit (display, headline); Roboto (title, body, label); Roboto Mono (mono)
Spacing: xs 4px, sm 8px, md 16px, lg 24px
Radius: sm 8px, md 12px, lg 20px, pill 100px
North Star: "The Glass Vault"
Rules:
- One accent rule. Use the indigo/blue primary on at most 10% of a screen.
- Nav gold rule. Gold (`#b8860b`) is only for navigation (active/hover nav items and their left bar).
- Data in mono rule. Numbers, IDs, and timestamps are always in Roboto Mono.
Elevation:
- ambient-low: 0 12px 40px rgba(0,0,0,0.06)
- hover-glow: 0 10px 25px rgba(63,81,181,0.1)
Don't:
- Don't use drop shadows as the main depth cue.
- Don't set financial data in the sans-serif font.
- Don't add accent colors beyond indigo/blue + gold + the status colors.
- Don't shrink padding below the 4px rhythm.
- Don't hardcode light colors on theme surfaces — use `html.dark` / `html:not(.dark)` and `var(--mud-palette-*)`.
Do:
- Do set numbers, IDs, IPs, and timestamps in Roboto Mono.
- Do use the indigo/blue primary sparingly (≤10% of a screen).
- Do show status with tinted badges, not solid fills.
- Do use blur for the main panel and dialogs; keep resting surfaces flat.
- Do mark credit/debit rows with the `3px` bar (green/red).
Full: .impeccable/design-full.md (read a section when you need its detail)
