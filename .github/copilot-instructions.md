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


# Milestone 5–7: Copilot Development Instructions

These instructions continue the existing development roadmap. Milestones 1–4 are already implemented. Do not recreate or unnecessarily refactor completed functionality.

## General rules for Milestones 5–7

- Work only within the scope of the current milestone.
- Reuse the existing command, event, snapshot, modifier-stack, race simulation, and harness architecture.
- Do not introduce a second implementation of functionality that already exists.
- Keep game rules in the Core project. The CLI must remain a client of the game core.
- All state-changing operations must go through the existing command system.
- Preserve deterministic simulation. Random outcomes must use the project's seeded random number generator.
- Prefer small, testable changes over large architectural rewrites.
- Add or update tests whenever game rules or state transitions change.
- Do not implement GUI functionality as part of these milestones.

---

# Milestone 5: Season and championship, with win/lose evaluation

## Objective

Implement a complete championship season that connects the existing race simulation to a calendar, championship standings, and the game's win/lose evaluation.

## Completion criteria

- A full season can be simulated from the first event to the final event.
- Race results contribute correctly to driver and constructors' championship standings.
- The game evaluates the player's season objectives and constructors' target.
- The player can win by meeting their objectives and constructors' target.
- The player can lose by going bankrupt and/or failing their objectives.
- Season progress and results can be saved and loaded without losing state.
- The season can be completed without manually modifying game state.

## Implementation tasks

### 5.1 Season model
- Introduce a season domain model.
- Represent the championship calendar and its events.
- Track the current event and overall season progress.
- Define the transition between events.
- Prevent invalid transitions, such as advancing beyond the final event.

### 5.2 Championship scoring
- Implement the championship points system.
- Track driver standings.
- Track constructors' standings.
- Update standings after each completed race.
- Handle ties consistently.
- Add tests for points allocation, standings updates, and tie-breaking.

### 5.3 Race weekend integration
- Connect the existing qualifying and race simulation to a season event.
- Associate race entries with the relevant teams and drivers.
- Transfer completed race results into championship standings.
- Ensure a race cannot accidentally contribute points more than once.
- Preserve the race seed and relevant command history for reproducibility.

### 5.4 Season progression
- Implement the transition from one completed event to the next.
- Introduce the between-race game phase.
- Ensure the player can inspect the updated championship and team state before advancing.
- Preserve season progress through save/load.

### 5.5 Objectives and season evaluation
- Introduce a model for team objectives.
- Support a constructors' championship target.
- Evaluate objectives at the appropriate points in the season.
- Implement win/lose evaluation:
  - Win by meeting objectives and the constructors' target.
  - Lose by going bankrupt and/or missing objectives.
- Make the evaluation rules explicit and testable.
- Provide a clear explanation of why the season was won or lost.

### 5.6 Tests
- Test a complete season using deterministic seeds.
- Test championship points across multiple races.
- Test season progression and final-event handling.
- Test save/load during an incomplete season.
- Test win and lose conditions independently.
- Test that a completed race cannot be counted twice.

**Do not implement multi-season progression or changing regulations here.** Those belong to the later multi-season milestone.

---

# Milestone 6a: Finance, sponsors, objectives

## Objective

Make money and objectives meaningful constraints throughout the season. The player should have to make financial decisions that affect their ability to compete.

## Completion criteria

- The team has a functioning budget and financial state.
- Income and expenses affect the team's available money.
- Sponsors provide income under defined conditions.
- Sponsor agreements can include objectives.
- Team objectives influence the season outcome.
- Financial decisions can contribute to bankruptcy.
- Financial and objective changes are represented through the existing command/event architecture.

## Implementation tasks

### 6a.1 Financial model
- Introduce a financial model for the team.
- Track available balance.
- Represent income and expenses.
- Define when financial transactions occur.
- Ensure transactions cannot silently modify the balance.
- Add transaction history so financial changes can be inspected.
- Define how bankruptcy is detected.

### 6a.2 Income and expenses
- Implement the initial sources of team income.
- Implement the initial categories of team expenses.
- Connect recurring costs to the appropriate game progression points.
- Ensure expenses are applied consistently when advancing through the season.
- Prevent duplicate financial transactions when loading or repeating a game phase.

### 6a.3 Sponsors
- Introduce sponsor domain models.
- Represent sponsor agreements and their financial terms.
- Support sponsor income.
- Support sponsor objectives where applicable.
- Define when sponsor payments are awarded or withheld.
- Ensure sponsor agreements interact correctly with the team's financial state.

### 6a.4 Objectives
- Introduce a reusable objective model.
- Support objectives with measurable completion conditions.
- Track objective progress.
- Evaluate objectives at their defined evaluation points.
- Connect objective results to the season evaluation from Milestone 5.

### 6a.5 CLI visibility
- Display the current budget.
- Display recent income and expenses.
- Display active sponsor agreements.
- Display objective progress and completion status.
- Keep presentation logic in the CLI and business rules in Core.

### 6a.6 Tests
- Test income and expense transactions.
- Test recurring financial costs.
- Test sponsor payments and objectives.
- Test bankruptcy conditions.
- Test objective progress and evaluation.
- Test save/load with active sponsor agreements and financial history.

---

# Milestone 6b: Staff, facilities, R&D, then practice

## Objective

Build the management systems that allow the player to improve their team over the course of a season. Investments should have measurable consequences for car performance.

## Completion criteria

- Staff attributes contribute to relevant team capabilities.
- Facilities influence the team's development capabilities.
- R&D investments improve car components through the existing modifier stack.
- Investments can produce measurable performance changes within a few races.
- The dashboard can explain where car ratings and performance modifiers originate.
- Practice is implemented as part of the race weekend after the main management and R&D systems are functional.

## Implementation tasks

### 6b.1 Staff
- Expand the existing staff model with relevant attributes.
- Define the responsibilities of each staff role.
- Connect staff attributes to relevant management or development systems.
- Ensure staff contributions are represented through explicit modifiers or calculations.
- Expose relevant staff information through snapshots.

### 6b.2 Facilities
- Expand the existing facility model.
- Represent facility levels and upgrade costs.
- Define the effects of facility upgrades.
- Connect facilities to relevant development capabilities.
- Ensure facility effects are visible and explainable.
- Integrate facility expenses with the financial system from Milestone 6a.

### 6b.3 R&D
- Expand the existing component model and modifier stack.
- Define the initial car components available for development.
- Allow the player to allocate resources to component development.
- Define how development progress is calculated.
- Connect staff and facilities to development where appropriate.
- Apply completed upgrades through the existing modifier stack.
- Ensure R&D investment can produce measurable performance changes within a few races.
- Ensure development costs interact with the financial system.

### 6b.4 Explainability
- Extend the existing explain query.
- Show how staff, facilities, and R&D contribute to relevant ratings.
- Preserve source attribution for modifiers.
- Make it possible to understand why a component or car rating changed.

### 6b.5 Practice
Implement practice after the main staff, facilities, and R&D systems are working.

- Introduce practice sessions into the race weekend.
- Define what practice is intended to achieve.
- Connect practice decisions to relevant race-weekend information.
- Ensure practice does not bypass the existing race simulation architecture.
- Keep practice decisions deterministic when replayed with the same seed and commands.

### 6b.6 Tests
- Test staff contributions.
- Test facility effects and upgrade costs.
- Test R&D allocation and development progress.
- Test completed upgrades and modifier attribution.
- Test that investments produce the expected changes in car ratings.
- Test practice outcomes and deterministic replay.

**Sequencing rule:** Practice is part of the intended v1 scope, but it should be implemented late. If development time becomes constrained, practice is one of the first features to defer.

---

# Milestone 6c: Driver contracts and market

## Objective

Allow the player to manage their driver lineup through contracts, recruitment, and releases while respecting the team's financial constraints.

## Completion criteria

- Drivers can be signed and released.
- Contracts have defined financial terms.
- Driver recruitment and retention respect the team's budget.
- Driver changes affect the team's race entries and performance.
- Driver contracts and lineup changes persist through save/load.
- The driver market operates through the existing command architecture.

## Implementation tasks

### 6c.1 Contract model
- Introduce a driver contract model.
- Represent contract duration and financial terms.
- Track contract status.
- Define when salaries and other contract costs are applied.
- Handle contract expiry.
- Prevent invalid contract states.

### 6c.2 Driver recruitment
- Introduce a driver market containing available drivers.
- Define how drivers become available.
- Allow the player to inspect relevant driver attributes.
- Display current ability and hidden potential using the existing visibility rules.
- Allow the player to sign an available driver.
- Validate contract terms and financial affordability before signing.

### 6c.3 Driver releases
- Allow the player to release a contracted driver.
- Define the financial consequences of releasing a driver.
- Prevent a team from entering a race with an invalid driver lineup.
- Ensure released drivers become available according to the market rules.

### 6c.4 Race integration
- Ensure the current team lineup is used when constructing race entries.
- Ensure driver changes affect the relevant race performance calculations.
- Prevent stale driver references from being used in future races.
- Preserve historical race results when a driver changes teams.

### 6c.5 CLI visibility
- Display the current driver lineup.
- Display contract information and relevant financial commitments.
- Display available drivers.
- Provide commands to sign and release drivers.

### 6c.6 Tests
- Test signing and releasing drivers.
- Test contract expiry.
- Test financial affordability.
- Test salary and release costs.
- Test race-entry generation after lineup changes.
- Test save/load with active contracts and market state.

---

# Milestone 7: AI team behaviour

## Objective

Make competing teams behave like independent organisations that make management decisions and participate in the championship without requiring player intervention.

AI teams should use the same underlying game rules and command system as the player.

## Completion criteria

- AI teams can make R&D decisions.
- AI teams can recruit and release drivers.
- AI teams manage their finances.
- AI decisions are executed through the same commands and validation rules available to the player.
- AI teams participate in the same season and race simulation.
- AI decisions are deterministic when the same seed and inputs are used.
- AI teams cannot bypass financial, contract, development, or game-state rules.

## Implementation tasks

### 7.1 AI team decision architecture
- Introduce an AI decision-making component.
- Define the information available to AI teams when making decisions.
- Separate decision-making from command execution.
- Have AI teams produce decisions that are translated into existing game commands.
- Reuse existing command validation rather than creating AI-specific shortcuts.
- Ensure AI decisions can be inspected and tested.

### 7.2 AI financial behaviour
- Implement basic financial decision-making.
- Ensure AI teams account for their available budget.
- Prevent AI teams from repeatedly making unaffordable commitments.
- Define how AI teams balance spending against their financial position.
- Ensure financial decisions respect the same rules as player decisions.

### 7.3 AI R&D behaviour
- Allow AI teams to allocate resources to car development.
- Define how AI teams choose which components to develop.
- Consider current car weaknesses and available resources.
- Ensure development decisions use the existing R&D and modifier systems.
- Avoid giving AI teams free upgrades or hidden performance bonuses.

### 7.4 AI driver-market behaviour
- Allow AI teams to evaluate available drivers.
- Allow AI teams to sign and release drivers.
- Ensure AI teams respect contract terms and financial constraints.
- Prevent multiple teams from signing the same available driver.
- Ensure AI lineup changes are reflected in future race entries.

### 7.5 AI decision consistency
- Ensure AI decisions use the project's seeded random number generator where randomness is required.
- Ensure decision ordering is stable and reproducible.
- Ensure the same seed and inputs produce the same AI decisions.
- Record AI-generated commands so decisions can be investigated and reproduced.
- Avoid introducing nondeterministic behaviour through unordered collections or uncontrolled external state.

### 7.6 Tests and simulation
- Test AI decisions independently from command execution.
- Test that AI commands pass through normal validation.
- Test AI financial constraints.
- Test AI R&D decisions and resulting car modifiers.
- Test AI driver recruitment and releases.
- Run full-season simulations with AI-controlled teams.
- Use the existing harness to inspect championship outcomes and team behaviour.

**Important:** AI teams should not receive special privileges that make them financially or technically exempt from the rules applied to the player. Difficulty should come from their decision-making quality, not hidden advantages.

---

## Development order

Follow this sequence unless a dependency requires a small adjustment:

1. Milestone 5 — Season and championship.
2. Milestone 6a — Finance, sponsors, objectives.
3. Milestone 6b — Staff, facilities, R&D, then practice.
4. Milestone 6c — Driver contracts and market.
5. Milestone 7 — AI team behaviour.

Do not begin Milestone 7 before the management systems it depends on are sufficiently functional.

## Scope and prioritisation

The intended v1 scope includes practice and additional race decisions. However, they should be sequenced late rather than blocking the core season and management systems.

If development time becomes constrained, defer features in this order:

1. Practice.
2. Additional race decisions that are not essential to the core strategy.
3. Further depth in staff, facilities, and sponsor systems.

Do not sacrifice the core season loop, financial constraints, R&D consequences, or AI team participation to implement optional depth prematurely.

<!-- mermaid-ai-skills:start -->
## Mermaid Diagrams

When the user asks to create, edit, or visualize a diagram, follow the
instructions in `.github/instructions/mermaid.instructions.md`.
<!-- mermaid-ai-skills:end -->
