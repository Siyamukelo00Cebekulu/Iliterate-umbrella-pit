# Paddock Master – GitHub Copilot Instructions

## 1. Project Overview

Paddock Master is a fictional motorsport management simulation inspired by Football Manager, Motorsport Manager and F1 Manager.

The player manages a racing team, making decisions about drivers, staff, car development, facilities, finances and race strategy.

The primary objective is to build a deterministic, data-driven and testable racing management simulation.

This is also a software engineering learning project. Code must remain understandable, maintainable and explainable by the project owner.

### Core principles

- The game simulation must be independent of its presentation layer.
- The core library must not reference CLI, Unity or other UI frameworks.
- The CLI and future Unity GUI are clients of the same game core.
- Game state changes must happen through explicit commands.
- State changes must produce observable events.
- Simulation randomness must be reproducible through an owned, seeded PRNG.
- Game content should be data-driven where practical.
- Important simulation behaviour must be covered by automated tests.
- Prefer simple, explicit designs over premature abstractions.
- Do not introduce unnecessary dependencies or architectural complexity.

## 2. Development Roadmap

Development follows the milestones below.

**Important:** Treat the milestones as an implementation sequence. Do not implement functionality from later milestones unless explicitly requested or required by an established dependency.

Before implementing a task:
1. Identify its milestone.
2. Check existing project architecture and conventions.
3. Identify dependencies and affected components.
4. Implement only the required scope.
5. Add or update tests.
6. Verify the relevant acceptance criteria.

Do not silently expand the scope of a task.

---

## Milestone 1: Foundation and Team Creation

### Objective

Establish the project architecture, initial domain model, deterministic league generation and basic game persistence.

### Acceptance criteria

- Creating a team and reloading it produces an identical game state.
- The same seed generates the same league.
- The Core library has no UI references.
- The solution builds successfully.
- Automated tests pass in CI.
- Every game state mutation goes through a command.
- Every successful state mutation emits an event.

### Required implementation

- Establish the solution structure:
  - Core
  - CLI
  - Tests
  - Harness
- Configure continuous integration.
- Implement an owned pseudo-random number generator (PRNG).
- Implement JSON content loading and validation.
- Introduce initial domain types:
  - Team
  - Driver
  - Staff
  - Car
  - Facility
- Implement league generation using name pools.
- Implement the command/event facade.
- Implement save/load functionality.
- Introduce a minimal game-flow state machine.

### Development constraints

- Do not introduce race simulation functionality yet.
- Keep domain types focused on representing game concepts.
- Do not place business rules inside CLI components.
- Ensure random generation uses the owned PRNG rather than uncontrolled global randomness.
- Validate external JSON content before using it.
- Ensure save/load preserves the complete relevant game state.

---

## Milestone 2: CLI Dashboard

### Objective

Provide the player with an initial management interface for inspecting their newly created team.

### Acceptance criteria

- Dashboard panels display:
  - Team information
  - Drivers
  - Staff
  - Car ratings
  - Facilities
  - Budget
- All dashboard information comes from state snapshots.
- The CLI contains no game business logic.
- Hidden potential is represented as ranges rather than exact values.
- The application runs on Windows and Linux.
- The engine spike outcome is documented.
- WebGL feasibility is recorded as an architectural decision.

### Required implementation

- Evaluate and select a TUI library:
  - Terminal.Gui
  - Spectre.Console
- Implement snapshot DTOs.
- Implement dashboard panels.
- Implement CLI navigation.
- Implement the engine technology spike.
- Record the spike outcome and WebGL feasibility in the decision log.

### Development constraints

- The CLI must consume read-only snapshots from the application layer.
- Do not duplicate domain calculations in the CLI.
- Do not expose hidden player information through dashboard snapshots.
- Keep presentation models separate from domain entities.
- Avoid coupling the game core to the selected TUI library.

---

## Milestone 3: Core Race Simulation

### Objective

Implement a deterministic qualifying and race simulation with meaningful strategic decisions.

### Acceptance criteria

- Qualifying and a 20-car race can run from a `RaceEntry` and seed.
- Identical seeds and commands produce identical simulation output.
- Pit, tyre and pace-mode commands work between laps.
- Races can be replayed from a command log.
- Tyre degradation affects race results.
- Fuel affects race results.
- Mechanical failures affect race results.
- Harness v0 reports the best car's win rate across 1,000 races.

### Required implementation

- Implement pace modelling.
- Implement tyre modelling.
- Implement fuel modelling.
- Implement mechanical failure modelling.
- Implement overtaking modelling.
- Implement a steppable simulation tick loop.
- Implement a command queue.
- Implement an event stream.
- Implement a baseline race strategy.
- Implement a harness runner.
- Persist harness results to SQLite.
- Implement golden-file tests.
- Implement a CLI race viewer with simulation speed control.

### Development constraints

- Race simulation must not depend on the CLI.
- All simulation randomness must use the seeded PRNG.
- Simulation inputs must be explicit and reproducible.
- Player commands must be processed at defined simulation boundaries.
- The simulation must support stepping, pausing and resuming.
- Race events should be observable without requiring the presentation layer to understand simulation internals.
- Do not introduce unnecessary real-world motorsport complexity before the core model is validated.

---

## Milestone 4: Integration – The Vertical Slice

### Objective

Connect management decisions to race performance and demonstrate a complete gameplay loop.

### Acceptance criteria

- Car ratings are derived through a modifier stack.
- The dashboard displays each rating's breakdown by source.
- Changing one management decision produces a measurable shift in finishing distributions across 1,000 harness races.
- The complete demonstration flow works:

  1. Create a team.
  2. Inspect the team.
  3. Make a management decision.
  4. Enter a race.
  5. Observe the race outcome.
  6. Inspect the consequences of the decision.

### Required implementation

- Implement the vehicle component model.
- Implement the `RaceEntry` builder.
- Implement a modifier stack with source attribution.
- Implement one minimal R&D allocation command.
- Implement an explain query for car ratings.
- Implement harness before/after comparisons.

### Development constraints

- Car ratings must be derived from explicit modifiers rather than unrelated hardcoded values.
- Each modifier must identify its source.
- The race simulation must receive a resolved race entry rather than directly accessing management systems.
- Management decisions must have measurable consequences.
- The explanation query must make rating calculations understandable to the player.
- Avoid implementing the complete R&D system at this stage.

---

## 3. Architecture and Code Organisation

Follow these architectural boundaries:

### Core

Owns:
- Domain entities.
- Domain rules.
- Simulation logic.
- Game state.
- Commands and events.
- Deterministic random generation.

Must not reference:
- CLI libraries.
- Unity.
- UI frameworks.
- Presentation-specific components.

### CLI

Owns:
- Terminal presentation.
- Navigation.
- User input.
- Rendering snapshots.
- Displaying events.

Must not own:
- Game rules.
- Race calculations.
- Financial calculations.
- Domain state mutations.

### Tests

Owns:
- Unit tests.
- Integration tests.
- Determinism tests.
- Regression tests.
- Golden-file tests.

### Harness

Owns:
- Automated simulation runs.
- Batch execution.
- Statistical reporting.
- Balance comparisons.
- Performance benchmarking.

Keep project dependencies explicit and avoid circular references.

## 4. Coding Standards

- Use clear, descriptive names.
- Prefer small, focused classes and methods.
- Follow established C# conventions.
- Use dependency injection where it provides a clear benefit.
- Prefer composition over unnecessary inheritance.
- Avoid global mutable state.
- Avoid static service locators.
- Keep side effects explicit.
- Handle errors deliberately.
- Use appropriate nullable reference type annotations.
- Document non-obvious simulation formulas and architectural decisions.
- Avoid unnecessary interfaces and abstractions.
- Do not introduce additional NuGet packages without establishing a clear need.

## 5. Testing Requirements

Every meaningful feature must include appropriate tests.

Prioritise:

- Deterministic behaviour.
- State consistency.
- Command validation.
- Event emission.
- Save/load consistency.
- Simulation correctness.
- Regression prevention.

Tests should verify observable behaviour rather than implementation details wherever practical.

When changing simulation formulas, update relevant tests and explain the expected impact.

Never modify or remove a failing test simply to make the test suite pass without first understanding the failure.

## 6. AI-Assisted Development and Project Ownership

This project is also intended to develop the owner's software engineering skills.

When implementing functionality:

- Explain unfamiliar concepts when they are relevant.
- Explain significant architectural decisions.
- Identify trade-offs between alternative approaches.
- Avoid generating unnecessarily complex implementations.
- Prefer code that can be understood and maintained independently.
- Do not silently introduce new architectural patterns.
- Do not implement an entire system when the task only requires a small part of it.

When a task involves a significant design decision, explain the reasoning before implementation.

When requirements are ambiguous, identify the ambiguity and ask for clarification rather than inventing requirements.

## 7. Working Agreement

Before making changes:

1. Inspect the relevant existing code.
2. Understand the current implementation.
3. Identify the scope of the requested change.
4. Identify the milestone and acceptance criteria it supports.
5. Explain any significant design decisions.

After making changes:

1. Summarise what was implemented.
2. Identify the files changed.
3. Explain important implementation decisions.
4. Report tests executed and their results.
5. Identify outstanding issues or assumptions.
6. State which acceptance criteria are now satisfied.

Never claim that a milestone is complete merely because its implementation tasks have been attempted. Completion must be demonstrated against its acceptance criteria.

**The guiding principle: Build a deterministic, understandable and testable simulation incrementally. Do not sacrifice project ownership or architectural clarity for implementation speed.**