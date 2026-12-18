## What and why

## How it was checked
- [ ] `dotnet build -c Release && dotnet test -c Release` (if apps/api changed)
- [ ] `npm run lint && npx tsc --noEmit && npm run check:i18n && npm run build` (if apps/web changed)
- [ ] New endpoints have allowed and denied tests
- [ ] `docs/DATA_PRIVACY.md` updated if personal data changed
- [ ] Security gate report or threat model updated if the attack surface changed
- [ ] No secrets, no paid service, no fabricated content
