# Visitor monthly allowance design

Status: approved by the owner on 2026-12-18 (chat). Changes PRD F-06 (plan limits) for visitors without an account.

## Why
A visitor may search 3 times a day per address, about 90 searches a month. A Free account is capped at 15 a month, so
creating an account lowers the allowance and the only gain is 5 favorites. The visitor allowance must sit below Free.

Counting visitors per month by address alone was rejected:
- the address key is a hash of day and address, kept two days, so it cannot be linked across days (a deliberate privacy
  choice). A monthly address key would keep a pseudonymous address hash for about 32 days;
- mobile carriers in Turkey put many people behind one address (CGNAT), and so do campus, dormitory and office networks.
  One person using 3 searches would lock everyone on that address out for a month;
- switching mobile data off and on gives a new address, so a monthly address cap is also easy to get around.

## Decision
Two layers:

1. **3 searches per calendar month per browser** (`Library:AnonymousMonthlySearches`, default 3). The count lives in a
   cookie `__Host-scentia-visitor` that holds only `month|count`, protected with ASP.NET Core Data Protection
   (purpose `Scentia.Library.VisitorAllowance.v1`, the same encrypted key ring as the session). Nothing is stored on the
   server for this layer.
2. **A per-address daily backstop**, unchanged in mechanism (`library.anonymous_usage`, hash of day and address, two
   days). `Library:AnonymousDailySearches` keeps its name and meaning (per address per day); the default goes from 3
   to 10 so that shared networks are not punished. It stops someone who clears the cookie again and again, and it
   protects the shared Scento budget.

Rules:
- The month is the UTC calendar month, like the Free monthly counter; the cookie expires at the start of the next month.
- The monthly layer is checked first and costs no database call; a visitor who is out of monthly searches does not use
  an address slot.
- A missing, tampered, unreadable or previous-month cookie counts as 0 used (same as a new browser). It can never
  raise the allowance above the setting.
- The new cookie value is written **only after the search succeeded**. A search that fails on our side therefore leaves
  the cookie as it was (the monthly refund), and the address slot is refunded as before.
- Signed-in users are not affected: they never receive or send this cookie's count, their plan limits apply.

Cookie: `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/` (required by the `__Host-` prefix), expires at the start of the
next UTC month. It is strictly necessary for a service the visitor asked for (the free searches) and holds no
identifier, so it is listed with the essential cookies, not behind the consent choice. To be confirmed by the lawyer
review planned before launch (`docs/DATA_PRIVACY.md`).

## API
- `ISearchGate.AdmitAsync(userId, clientAddress, visitorToken, ct)`: the endpoint passes the cookie value for visitors.
- `SearchAdmission` gains `VisitorToken` and `VisitorTokenExpires`; the endpoint writes the cookie from them after a
  successful search.
- Port `IVisitorAllowanceToken` (Library.Application), implemented with Data Protection in Library.Infrastructure.
- 429 answers for visitors: `reason = "visitor_monthly"` (month used up, `resetsAt` = start of next UTC month) or
  `reason = "daily"` (address backstop, `resetsAt` = next UTC midnight); `anonymous = true` in both.
- `quota` in a visitor's search answer: `remainingThisMonth` = monthly searches left (was `null`), `remainingToday` = the
  smaller of what the month and the address still allow.

## Web
- After a visitor search: "N free searches left this month".
- When a visitor is blocked: a message for the reason, links to create an account and to sign in, and the current
  selection (notes, avoided notes, filters, preference) is saved in `localStorage` (`scentia-pending-search`, note ids
  only, kept at most 24 hours, removed once restored).
- On the finder page the saved selection is restored and the visitor is told so; the search is **not** run
  automatically, because that would spend a search the person did not ask for.

## Privacy
- No new server-side personal data. The cookie holds a month and a number; the saved selection stays on the device.
- `docs/DATA_PRIVACY.md` and the cookie notice (`cookies.p1`, en and tr) list both.

## Tests
- Visitor with cookies: 3 searches allowed with `remainingThisMonth` 2, 1, 0; the 4th answers 429 `visitor_monthly` with
  `resetsAt` at the start of next month.
- Cookie attributes: `__Host-` name, HttpOnly, Secure, SameSite=Strict, Path=/, an expiry.
- A tampered cookie is treated as a new browser and is replaced.
- A cookie from a previous month starts the count again; a current-month cookie that is used up is refused without
  using an address slot.
- A signed-in user's search sets no visitor cookie.
- Existing address tests (daily backstop, forged forwarding headers, hash-only storage) keep passing.

## Out of scope
- Making two-step sign-in optional for users (it affects the security model; needs its own ADR and gate).
- Changing Free, Essential or Premium limits.
