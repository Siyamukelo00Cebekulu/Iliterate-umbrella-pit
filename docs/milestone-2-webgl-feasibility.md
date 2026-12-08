# Milestone 2 WebGL Feasibility

## Assessment

WebGL export is feasible for a Unity client, subject to Unity WebGL platform
constraints. Paddock Master's Core .NET logic can be shared conceptually, but
browser hosting is not a reason to run the CLI or direct file-system persistence
inside a browser.

## Architectural constraints

- Keep deterministic domain and simulation logic framework-free.
- Implement Unity/WebGL persistence behind a platform adapter.
- Do not access browser APIs or Unity APIs from Core.
- Move browser save storage, such as IndexedDB, outside Core.
- Revisit native-only dependencies before a WebGL build.

## Decision

Record WebGL as feasible as a future Unity deployment target. Defer implementation
until the Core and management/race slices establish stable boundaries.
