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

## Revisit later (added 2026-12-17, owner: "do not forget")

Dependency upgrades closed on purpose; each needs a fresh look when its condition is met.

| Item | Why it waits | Revisit when |
|---|---|---|
| TypeScript 7 (was PR #26) | `tsc` and `next build` work (remove `baseUrl` from tsconfig), but typescript-eslint does not support TS 7.0, so lint breaks | typescript-eslint supports TS 7 |
| `@types/node` 26 (was PR #47) | Runtime is now Node 24 and `@types/node` is ^24; types must match the Docker Node major | we move the runtime to Node 26 (see ADR-032) |
| Node 25 image (was PR #24) | Not an LTS release; closed for good. Node 24 LTS is in use since ADR-032 | none |
| .NET 11 images (was PRs #22, #23) | Not an LTS release; the app targets .NET 10 LTS | .NET 11 LTS or the next LTS, after tests and image scan |
| gitleaks-action 3 (was PR #7) | Needs a licence key for organisations; CI currently uses the free version | check the licence terms or switch to the gitleaks CLI |
| Refund of a cancelled extra subscription (M5-f) | Refund is a money action and depends on the payment provider (see ADR in the abstraction design) | payment provider chosen |
| Provider-neutral billing column names | Rename `Stripe*` columns and add a `provider` column with the second provider | second provider added |

### Dependency majors review (2026-12-20)

Checked on 2026-12-20; nothing was safe to upgrade, so no dependency changed. Dependabot ignore rules in `.github/dependabot.yml` match this table.

| Item | Finding | Decision | Revisit when |
|---|---|---|---|
| TypeScript 7 (7.1.2 is `latest` on npm) | `typescript-eslint` 8.76.0 (what `eslint-config-next` 16.5.1 uses) still declares `typescript >=4.8.4 <6.1.0`, so lint would break | Leave on 5.9 | typescript-eslint lists TS 7 in its peer range |
| `@types/node` 26 (26.6.12) | Runtime is Node 24 (ADR-032) and the types must match the runtime major. Next 16.5.1 declares `node >=20.9.0`, so Node 26 is allowed, but we have not run our build and e2e suite on it | Leave on ^24 | we decide to move the runtime to Node 26 (an ADR, not a Dependabot bump) |
| Node 25 image | Not an LTS release | Closed for good; Dependabot ignores Node majors above 24 in the Docker ecosystem until ADR-032 is replaced | none |
| .NET 11 images | .NET 11 is STS (support until November 2028, same date as .NET 10 LTS); the app targets .NET 10 LTS (source: learn.microsoft.com releases-and-support, read 2026-12-20) | Leave on .NET 10; Dependabot ignores .NET majors above 10 | the next LTS .NET release, after tests and image scan |
| gitleaks-action 3 | The README now shows `@v3` (Node 24 runtime, same inputs) and says `GITLEAKS_LICENSE` is only needed for organisation-owned repositories. This repository is owned by a personal account (`Atlass000`), so v2 and v3 are both free. We could not confirm the `v3` tag itself from this environment (GitHub access is limited to this repository) | Leave `@v2` until the tag is confirmed; a wrong tag would break the secret scan | someone with access confirms `gitleaks/gitleaks-action` has a `v3` tag, then change the one line in `security.yml` |
