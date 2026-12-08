# Milestone 2 Engine Technology Spike

## Spike outcome

Paddock Master Core was kept framework-free and exposed read-only snapshots.
The CLI rendered those snapshots without implementing game rules or calculations.
This confirms that the Core can be consumed by a presentation project without
adding a Unity or terminal dependency.

## Recommended engine direction

Use Unity for a future graphical client, but do not start Unity integration in
Milestone 2. First stabilise the shared Core API and snapshot/query boundaries.
A Unity adapter would call Core commands and render Core snapshots.
