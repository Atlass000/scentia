# Security policy

Scentia is a work in progress and has not been released to the public yet.

## Reporting a vulnerability

Please do not open a public issue for a security problem.

Use GitHub's private reporting: open the **Security** tab of this repository, choose **Report a vulnerability**, and describe
what you found, how to reproduce it, and what you think the impact is. We will acknowledge your report within 5 working days
and keep you informed until it is fixed.

## Scope

In scope: the code in this repository (`apps/api`, `apps/web`, `infra`) and anything deployed from it.
Out of scope: social engineering, physical attacks, denial of service by sheer volume, and the frozen legacy code in
`app/`, `backend/` and `admin/` (kept only as a reference).

## Good-faith research

Test only against your own accounts and your own local copy. Do not access other people's data, and stop and tell us if you
come across any. We will not take action against research done in good faith under these rules.

## What we do

Security work is tracked in `docs/SECURITY_ASVS.md` (OWASP ASVS Level 2) and every milestone passes the gate described in
`docs/SECURITY_GATE.md`.
