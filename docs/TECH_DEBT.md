# Technical debt

Items found in the M0 audit (2026-12-09). Items 1-9 concerned the legacy Expo/Firebase code and are closed
by its removal (docs/LEGACY.md). Open debt now lives in the security-gate reports (docs/security-gates/).
Owner decision 2026-12-09: web first, native apps later.

| # | Item | Why it matters | Planned |
|---|---|---|---|
| 1 | Web build does not work: `react-native-web` missing; `react-native-mmkv`, `@stripe/stripe-react-native`, `expo-notifications`, `expo-haptics` are native-only | no web release possible | web-platform decision in M1, work in M4 |
| 2 | Expo 51 / RN 0.74 are old | security and store requirements | M5 (after web decision) |
| 3 | `npm audit` advisories (grpc-js, xmldom, cross-spawn, decode-uri-component, …), mostly transitive/dev tools | review runtime impact before launch | M5 |
| 4 | `lastActiveAt` is never written, so `sendReEngagementPush` finds nobody; re-engagement push is capped at 200 | feature silently does nothing | decide: remove or implement (M4) |
| 5 | No account-deletion screen (backend `onUserDeleted` exists) | privacy law, store rules | M2/M4 |
| 6 | No monitoring, error tracking or deployment doc | cannot operate production | M6 |
| 7 | ADR-009: payments decision open (Stripe web checkout is fine for web-only) | blocks any app-store release | owner decision |
| 8 | `app.json` / `eas.json` hold placeholders (EAS project id, Apple ids) | native release only | when native starts |
| 9 | App Check not enabled | abuse of callables | M2 |
