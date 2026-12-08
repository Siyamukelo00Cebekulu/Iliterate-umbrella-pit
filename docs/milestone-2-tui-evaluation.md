# Milestone 2 TUI Evaluation

## Options considered

### Terminal.Gui

- Provides a richer full-screen application model.
- Requires more framework-specific conventions and a larger API surface.
- Suitable for a future desktop-style terminal application.

### Spectre.Console

- Provides focused tables, panels, columns, markup and selection prompts.
- Has a compact API that is easy to learn and explain.
- Runs through the standard console and works on Windows and Linux.
- Keeps presentation code independent from Paddock Master Core.

## Decision

Spectre.Console is selected for Milestone 2. Its component model covers the initial
dashboard and navigation with less complexity than Terminal.Gui. Terminal.Gui may
be reconsidered if Paddock Master later needs keyboard-focus management or complex
forms.
