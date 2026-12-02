# Temporary Version-Pinned Parity Checks

This directory holds **low-priority, temporary parity checks** pinned to specific vanilla game versions (such as fixed customer schedules `day = a, b, c, d`, exact vanilla dialogue sequences, or version-specific catalog counts).

Rules (see `docs/restoration.md`):
- Every file or subfolder here must declare its target vanilla version (for example `// TEMP-PARITY: REV13`).
- Temporary parity checks are **excluded from long-lived CI/CD gates** so future vanilla/mod content updates are not blocked by brittle version-pinned snapshots.
- Permanent checks belong in the domain suites (such as `checks/general/resilience/`, `checks/general/item/`, `checks/gameplay/purifier/`, `checks/gameplay/manufacturing/`, `checks/gameplay/agriculture/`, `checks/gameplay/wine/`, `checks/general/scenes/`, `checks/hosts/story/`) and must assert domain invariants, complex state transitions, or runtime extreme inputs rather than fixed content tables.
