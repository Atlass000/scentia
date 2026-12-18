# Security gate F1: decisions and engineering base

Method: `docs/SECURITY_GATE.md`. Design: `docs/superpowers/specs/2026-12-18-f1-decisions-and-base-design.md`.
Red findings come from reading the code and docs; they are not new automated attacks and this is a self-assessment, not an independent test.
F1 is documentation and process only so far: no application code was changed for this report.

## Scope
ADR-021 to ADR-029 (proposed), `CHANGELOG.md` and versioning rule, staging and restore-drill runbook sections, STRIDE review F1 in `THREAT_MODEL.md`.
Observability, OpenAPI export and the staging overlay are separate code items.

## Red findings (from reading code and docs)
| Id | Severity | Finding | Status |
|---|---|---|---|
| RT-F1-a | Medium | Per-address throttling of password-reset mails is missing (only per IP), already listed in `THREAT_MODEL.md` T12 | Open |
| RT-F1-b | Low | `THREAT_MODEL.md` "Accepted and open risks" items 6 (no MFA) and 7 (no audit retention) are outdated: two-step sign-in (M5) and the retention job (M6) exist | Open (doc fix) |
| RT-F1-c | Medium | ADR-029, if confirmed, makes 2FA optional for users; nothing in code yet proves admins stay forced to use it | Open, applies only if ADR-029 is confirmed |
| RT-F1-d | Medium | ADR-028, if confirmed, removes the anonymous search cap; abuse protection would then rest on per-address limits and the source budget (T22, T30), which behind the real proxy are untested | Open, applies only if ADR-028 is confirmed |
| RT-F1-e | Low | Billing has event ids but no user-visible payment history or admin-style audit of subscription changes (Repudiation) | Open |
| RT-F1-f | Low | No alerting on bursts of failed logins or webhook failures | Open (planned in `SECURITY_GATE.md`) |
| RT-F1-g | Info | ADR-025: licence for Scento is not yet confirmed in writing | Open, owner |
| RT-F1-h | Info | Backups are not encrypted on disk (M6-b) | Open |

No Critical or High findings.

## Blue fixes
| Id | Fix |
|---|---|
| RT-F1-c, RT-F1-d | ADR-028 and ADR-029 state that they change today's behaviour and are not applied until the owner confirms; consequences list the tests needed first |
| RT-F1-b | Marked in the STRIDE review; the text itself is left for the owner-confirmed cleanup |
| All | Gaps recorded in the STRIDE review F1 table instead of being hidden |

## Observability rows
| Check | Status |
|---|---|
| Structured JSON logs contain no passwords, tokens, mail bodies or full request bodies | verified: `ObservabilityTests` (failed login with `?token=` logs no password, token or e-mail); request log writes method, redacted path, status, duration only |
| OTLP export and Sentry are off unless `OpenTelemetry:Endpoint` / `Sentry:Dsn` is set | verified by tests (off by default, endpoint registers the provider). Not covered: Sentry's own pipeline honouring `BeforeSend` at runtime (needs a real DSN; check at staging) |
| Traces and metrics carry no personal data (e-mail, IP, query text) | partly verified: Sentry events scrubbed (test); ASP.NET Core instrumentation records the URL path only. Re-check span attributes against a real collector at staging |
| Observability endpoints and settings added to `docs/ENVIRONMENT.md` and `docs/DATA_PRIVACY.md` | done |

## Infrastructure rows
| Check | Status |
|---|---|
| Staging runs as a separate compose project, subdomain, database, Stripe test keys only | pending: needs the server |
| Restore drill passed and logged in `docs/RUNBOOK.md` | pending: needs the server |

## Open items
RT-F1-a, b, c (conditional), d (conditional), e, f, g, h above; the observability and infrastructure rows; owner confirmation of ADR-021 to ADR-029 before F2 starts.
