# UI work uses the Impeccable skill

When implementing any user-facing WPF UI for this project — XAML Views, window chrome, layout, visual styling, control templates, theming, or the look and feel of ViewModels' bound surfaces — activate and follow the **impeccable** skill before writing or editing that UI. Do not hand-roll the visual design ad hoc.

## When this applies

Apply Impeccable to the presentation-layer design work, concentrated in the spec's **Milestone 8 — UI wiring & polish**:

- **Task 23** — ViewModels (`UnlockViewModel`, `VaultViewModel`, `CredentialEditViewModel`, `ChangeMasterPasswordViewModel`): the binding contract and state the Views render.
- **Task 24** — XAML Views (Unlock, Vault, Credential edit, Change master password) and app startup wiring: this is the core visual build.

It also applies to any later refinement of those screens (styling, spacing, typography, color, motion, empty/error states, accessibility).

It does **not** apply to non-visual tasks: the encryption core, data access, services, the session state machine, DI wiring that has no visual output, or tests. Build those directly per the spec.

## How to apply it

1. **First UI task:** PRODUCT.md already exists at the project root (product truth is captured — do not re-run `init`). There is no DESIGN.md and no UI yet, so the first screen needs a visual world established. Invoke the impeccable skill and let its new-work flow establish the visual world and the surface, then build.
2. Treat the surface **mode** as Operate: this is a security tool the user operates (unlock, browse, edit credentials), so scanability, consistency, native Windows/WPF desktop conventions, and the real usage scene outrank expression. Brand shows in precise detail, not decoration.
3. Honor the product constraints in PRODUCT.md: Windows-only WPF desktop (keyboard + mouse, windowed, Fluent/WPF idioms — not web or mobile patterns), single local user, security-first. The lock screen and locked state must never hint at decrypted data.
4. Follow the spec's requirements and design for behavior; Impeccable governs the visual craft, not the functional contract. The two must agree — if a visual choice would violate a requirement (e.g. showing credential data while locked), the requirement wins.

## Platform note

This is a native WPF desktop app. Impeccable's platform schema tracks web/iOS/Android/adaptive; PRODUCT.md records the honest value `windows`. Apply Impeccable's general craft principles (hierarchy, layout, typography, color, motion, accessibility) with desktop conventions, not mobile or web ones.
