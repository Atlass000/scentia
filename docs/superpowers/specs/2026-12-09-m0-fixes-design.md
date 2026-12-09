# M0 fixes — design

Date: 2026-12-09 · Branch: `claude/project-thread-k73i43` · Status: awaiting owner approval

Fixes the problems found in the M0 audit that can be closed without new features. Web-only for now
(owner decision 2026-12-09): no native-app work here.

## Changes

1. **Referral codes.** The app derived a code from the uid (guessable, collisions possible) and
   `referrals/*` was readable by every signed-in user. Now a callable `getMyReferral` creates the code
   on the server (random, collision-checked) and returns it with the stats. Rules: `referrals/{uid}`
   readable by owner and admin only, never created by clients. Redemption stays in `applyReferralCode`.
2. **Push functions.** `sendManualPush` checked only that `admins/{uid}` exists (rules and
   `reviewSubmission` also check `role == 'admin'`) and did not validate input. One shared
   `assertAdmin` helper now; zod input (title ≤ 100, body ≤ 300, ≤ 200 target uids). Weekly and
   re-engagement pushes page through all users instead of stopping at 500/200.
3. **Search quota.** A search that fails after the quota was charged now refunds it.
4. **Tooling.** Root scripts used yarn; CI uses npm. Scripts switched to npm workspaces.

## Out of scope (recorded in docs/TECH_DEBT.md)

Web build (react-native-web, native-only modules), dependency upgrades (Expo 51 → current),
account-deletion screen, observability, deployment docs.
