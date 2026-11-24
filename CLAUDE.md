# CLAUDE.md

@AGENTS.md

## Notes for Claude

- The owner, Atlas, writes in Turkish; reply in Turkish unless asked otherwise. Code, commits,
  docs and UI keys stay in English.
- Before building a feature: agree the approach and write a short design in
  `docs/superpowers/specs/`, then a plan in `docs/superpowers/plans/`.
- The Firestore emulator cannot be downloaded from Claude cloud sessions (storage.googleapis.com
  is not reachable). Run `npm test -w backend` locally; rely on CI for `test:rules`.
