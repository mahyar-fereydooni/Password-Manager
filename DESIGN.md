---
name: Password Manager
description: Native Windows controls for focused credential tasks
colors:
  primary: "#185B6A"
  ink: "#1B2D37"
  secondary-text: "#4C606B"
  canvas: "#F3F6F7"
  header: "#E3EBEF"
  field-border: "#7A8D97"
  list-border: "#CED8DD"
  surface: "#FFFFFF"
  error: "#9D2535"
typography:
  heading:
    fontFamily: "Segoe UI"
    fontSize: "26px"
    fontWeight: 600
  title:
    fontFamily: "Segoe UI"
    fontSize: "18px"
    fontWeight: 600
  body:
    fontFamily: "Segoe UI"
    fontSize: "14px"
    fontWeight: 400
  helper:
    fontFamily: "Segoe UI"
    fontSize: "12px"
    fontWeight: 400
spacing:
  compact: "8px"
  related: "12px"
  group: "16px"
  section: "24px"
  outer: "32px"
components:
  button-primary:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.surface}"
    typography: "{typography.body}"
    padding: "8px 14px"
  text-input:
    typography: "{typography.body}"
    padding: "7px 9px"
  credential-row:
    typography: "{typography.body}"
    padding: "12px 10px"
---

# Design System: Password Manager

## Overview

**Creative North Star: "A clear desktop workspace"**

Password Manager is a native Windows WPF application for brief, focused credential tasks. The visual system uses cool light surfaces, restrained teal primary actions, and familiar desktop controls. It favors readable fields and explicit state changes over decorative imagery.

Use Segoe UI, native keyboard and focus behavior, and flat separation through spacing, surface tone, and borders. The system is intended for a windowed desktop in ordinary room light; it is not a web or mobile interface.

**Key Characteristics:**

- Native Windows controls and keyboard conventions.
- Cool light surfaces with teal primary actions.
- Compact lists beside spacious, readable forms.
- Explicit validation, busy, empty, and locked states.

This is a record of the built WPF system. Source authority is `src/PasswordManager.Presentation/App.xaml`, with layout in `MainWindow.xaml` and `Views/`. Portable `px` token values represent WPF device-independent units (one unit is 1/96 inch before display scaling); they are not physical pixel promises. `PRODUCT.md` retains its `windows` platform value.

## Colors

Cool gray-blue surfaces support dark text, with muted teal reserved for the primary action.

### Primary

- **Deep teal** (`primary`) identifies the main action, with white text.

### Neutral

- **Blue-black ink** (`ink`) is the window's inherited foreground.
- **Slate text** (`secondary-text`) carries guidance and subordinate descriptions.
- **Cool canvas** (`canvas`) fills the application body.
- **Blue-gray header** (`header`) separates the persistent application bar.
- **White surface** (`surface`) supports fields and the password-change panel.
- **Slate border** (`field-border`) defines fields and the password-change panel; **pale border** (`list-border`) bounds the credential list.

### State

- **Deep red** (`error`) marks field validation and unlock errors. Error text uses a polite accessibility live region and collapses when empty.
- Selection, hover, pressed, disabled, and focus colors otherwise belong to the active Windows/WPF control theme; there is no custom state-color ramp.

**The Action Accent Rule.** Use teal for the primary action, not decorative emphasis.

## Typography

Segoe UI carries every role. Headings are semibold; body text and labels remain regular and sentence case. The window title and shared subheading style use the title role. Small helper copy uses the helper role.

Text wraps by default. WPF supplies normal line metrics; no custom line-height, letter-spacing, or alternate display face is defined. Labels and controls retain native theme behavior where they do not inherit the window foreground.

## Layout

Use tight spacing within labeled field groups and larger separation between tasks. The shared field and button styles have a minimum height of 36 device-independent units. Button rows separate neighboring actions by 8 units.

The current window starts at 1080 × 780 units and supports a minimum of 820 × 620. Its header uses 24 units of horizontal and 16 units of vertical padding. The main vault uses 24-unit outer margins and a 24-unit gutter, with a 290-unit credential column and a flexible work area. The work area scrolls vertically when needed. These are desktop window constraints, not web breakpoints.

Setup and unlock use a centered 400-unit form and 32-unit margins. The password-change panel uses 28-unit internal padding with a 480-unit maximum form width. These are observed surface layouts, not mandatory dimensions for every future screen.

## Elevation & Depth

The application defines no custom shadows. Header tone, white form surfaces, spacing, and thin borders provide separation. Windows supplies the native window and control chrome. Progress uses native indeterminate progress bars; no custom animation duration or easing is defined.

## Shapes

The shell is rectilinear. Custom borders use their default square corners. Native controls retain the active WPF theme's shape; there is no project-wide radius scale or custom control template.

## Components

### Buttons

Primary buttons use the accent style; secondary buttons retain the native theme. All use the shared padding and minimum height. Hover, focus, pressed, and disabled visuals remain native. Access keys and the lock shortcut are desktop affordances, not decorative text.

### Inputs and validation

Text fields and password fields share the same minimum height, padding, and border color. Labels sit above fields and target their controls. Field-level errors appear directly below the relevant input. Password entry uses native PasswordBox controls; ordinary text fields disable undo history. Native focus behavior is preserved.

### Credential list

Rows stretch across the list width and use the credential-row padding. The list displays service names, with native selection and focus treatment. An empty-state message occupies the list area without intercepting pointer input.

### Workspace and password change

The header holds application-level actions. Category management expands beside the list. Credential viewing and editing use the adjacent work area. The master-password form occupies a separate bordered white panel while retaining the application header.

### Feedback

Operation progress appears as an indeterminate bar. Work-area controls disable while an operation runs. Status text is exposed through polite live regions where declared in XAML. Hidden-password and lockout copy describes the current state directly.

## Do's and Don'ts

### Do:

- Do use the shared WPF resource styles for headings, fields, and primary actions.
- Do keep labels visible above fields and preserve keyboard access and native focus indicators.
- Do use scrollable work areas when content exceeds the supported window size.
- Do clear sensitive presentation content when the vault leaves the unlocked state.

### Don't:

- Don't substitute web or mobile navigation patterns for desktop conventions.
- Don't show credential names or details on the locked or disconnected screen.
- Don't introduce decorative imagery, shadows, or a second accent as though they were part of the established system.
