# Legacy code

The first version of Scentia (Expo/React Native app in `app/`, Firebase Functions and Firestore rules in
`backend/`, Next.js admin in `admin/`) was removed after the rebuild on the new stack (ADR-013..019).
It had no real users, so no data migration was needed. The last commit that contains it is `30901c2`;
browse it with `git show 30901c2:app/...`. Old design notes remain in `docs/DECISIONS.md`,
`docs/DATABASE_SCHEMA.md` and `docs/MIGRATION_STRATEGY.md` as history.
