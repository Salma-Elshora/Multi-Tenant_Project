# Design research — Resturanto

The brief required a specific research order: **Impeccable → Transitions.dev → GetLayers**,
with GetLayers last because it is the most commercial and the least reusable without a
purchase. This document records what each source is, what was actually used in the build,
and what was deliberately left out. No paid product was purchased.

Date of research: November 2026.

---

## 1. Impeccable (free, open source)

- Site: <https://impeccable.style> · Repo: <https://github.com/pbakaus/impeccable>
- License: Apache-2.0. Install: `npx impeccable install` (supports OpenCode, Claude Code,
  Codex, Cursor, Copilot).
- It is a *design skill for coding agents*: 24 commands (`init`, `critique`, `polish`,
  `audit`, `detect`, …) plus a deterministic detector with dozens of rules against
  "AI-looking" frontend design.

### What we took

| Impeccable principle | Where it shows up in Resturanto |
| --- | --- |
| One restrained palette, no rainbow of accents | `tokens.css`: ink / cream / lime / coral only |
| Type does the work: a display face + a UI face + a mono face | Space Grotesk (headings), Inter (UI), IBM Plex Mono (numbers, labels, ids) |
| No default Bootstrap look | Bootstrap grid is present, but no Bootstrap component is used; every control is custom CSS |
| Numbers must feel like data | `.num`, `.mono`, tabular figures, right-aligned table columns |
| Avoid decorative gradients and glassmorphism | Flat surfaces, 1px borders, one overlay shadow reserved for dialogs/toasts |
| Respect reduced motion | Global `prefers-reduced-motion` guard in `base.css` |

### What we did not take

- The installer was not run into the repo: the project must stay a plain ASP.NET Core
  solution that any teammate can clone and build without a Node toolchain. The *guidance*
  was applied by hand instead.
- The Impeccable Pro "worlds" (paid design directions) were not purchased.

---

## 2. Transitions.dev (free library, paid Pro tier)

- Site: <https://transitions.dev> · Repo: <https://github.com/Jakubantalik/transitions.dev>
- Free: the open transition library, the free skill, the free Motion Agent.
  Pro is $12/month (or $149 lifetime) and unlocks the full 30-transition Pro library.
- Every snippet is self-contained CSS: semantic custom properties on `:root`, rules
  namespaced under `t-` classes, and a `prefers-reduced-motion` guard.

### What we took

- The **shape** of the motion system, not the snippets verbatim:
  - two durations only (`--fast: 120ms`, `--normal: 200ms`) and one easing curve
    (`cubic-bezier(.2,.7,.3,1)`), declared in `tokens.css`;
  - transitions limited to colour, border, background, transform — never layout
    properties such as `width`/`height`;
  - motion used only to confirm an action: button press (`translateY(1px)`), toast entry,
    sidebar slide on mobile, password reveal.
- A single reduced-motion guard that neutralises all of it.

### What we did not take

- No Pro transitions were purchased, and no React variant was used (the stack is Razor).
- No entrance animations on page load: the dashboard appears instantly, which is what a
  cashier at 21:00 needs.

---

## 3. GetLayers (paid; research only)

- Site: <https://www.getlayers.ai>
- Free tier: a curated set of layers. Premium templates, 3D scenes, gradients and the
  **MCP server** require paid plans (Full Stack is lifetime-only).
- It produces cinematic, marketing-style landing pages: large 3D scenes, animated
  backgrounds, gradient meshes.

### What we took

- Only one idea: **a strong, single, full-bleed visual moment per screen**. In Resturanto
  that is the split auth screen (`_AuthLayout`) — a dark brand panel with a faint grid and
  one lime radial glow, next to a quiet form. No 3D, no video, no animated background.

### What we did not take (and why)

- **No purchase, no MCP integration.** GetLayers is out of scope for a graduation project
  that must run offline on a laptop, and its aesthetic (cinematic 3D) fights the
  requirement that the product look like a working operational SaaS.
- No generated assets: every pixel in the app is CSS or a self-hosted icon/font.

---

## Outcome

The three sources were used in the required order and only as *constraints*, not as
templates:

1. Impeccable defined the rules (palette discipline, typography, data-first layout).
2. Transitions.dev defined the motion budget (two durations, one curve, reduced-motion).
3. GetLayers contributed one composition idea (single hero moment) and nothing else.

The resulting system is six CSS files under `src/Resturanto.Web/wwwroot/css/`:
`tokens.css`, `base.css`, `components.css`, `layout.css`, `auth.css`, `fonts.css`.
All fonts and the Lucide icon set are self-hosted, so the demo works with no network.
