# GitHub automation

What runs on GitHub for this repository, and which settings the owner keeps in the repository settings.
Everything here is free for a public repository. Nothing in this list may be switched to a paid plan
without the owner's approval (AGENTS.md rule 6).

## Workflows (`.github/workflows/`)

| Workflow | Jobs | When | Blocks merge |
|---|---|---|---|
| `platform.yml` | API build and test, Web lint/typecheck/i18n/contrast/build/e2e/audit, container builds | every PR, pushes to main touching apps/infra | API and Web jobs are required checks |
| `security.yml` | gitleaks, CodeQL (C#, TypeScript, Actions, `security-extended`), npm audit, NuGet vulnerabilities, Trivy image scan, Trivy config scan | every PR, main, Mondays | gitleaks and CodeQL are required checks |
| `dependency-review.yml` | fails a PR that adds a dependency with a high or critical advisory | PRs to main | no (recommended to require) |
| `workflow-lint.yml` | zizmor (workflow security, results in the Security tab) and actionlint (syntax) | PRs and pushes touching `.github/`, Mondays | no |
| `scorecard.yml` | OpenSSF Scorecard, results in the Security tab and on the public Scorecard site | main, Mondays | no |
| `labeler.yml` | adds area labels (api, web, infra, docs, ci, security, privacy) by path, see `.github/labeler.yml` | PRs from this repository | no |

Rules for workflow files (checked by zizmor):

- Every third-party and GitHub action is pinned to a full commit SHA with the version in a comment.
  Dependabot updates the SHA and the comment together.
- Each workflow starts with the smallest token permissions; jobs that upload results add `security-events: write`.
- `actions/checkout` always runs with `persist-credentials: false`.
- No `pull_request_target`, and no PR-controlled text inside `run:` scripts.

## Dependabot (`.github/dependabot.yml`)

Weekly on Mondays for npm, NuGet, Dockerfiles, docker compose files and GitHub Actions. Minor and patch
updates are grouped per ecosystem; majors come one by one. A 3-day cooldown skips releases that are only
days old. Security updates (Dependabot alerts) are separate and arrive as soon as an advisory is published.
Some majors were closed on purpose on 2026-12-17 (TypeScript 7, @types/node 26, Node 25, .NET 11,
gitleaks-action) and are to be revisited when stable.

## Release notes

`.github/release.yml` sorts GitHub's generated release notes by the labeler's labels. When a version is
tagged (see "Versioning" in `docs/DEVELOPMENT.md`), create the release with "Generate release notes" and
copy the matching `CHANGELOG.md` section into it.

## Settings the owner keeps (Settings tab, not in git)

Current state checked on 2026-12-18. Items marked "to do" need the owner.

| Setting | Where | State |
|---|---|---|
| Dependabot alerts and security updates | Advanced Security | on |
| Secret scanning and push protection | Advanced Security | on |
| Private vulnerability reporting | Advanced Security | on |
| Ruleset `protect-main` (PR, no force push or delete, 4 required checks) | Rules > Rulesets | on |
| Secret scanning: non-provider patterns, validity checks | Advanced Security | to do |
| Copilot Autofix for CodeQL alerts | Advanced Security > Code scanning | to do (free on public repos) |
| CodeQL "default setup" | Advanced Security > Code scanning | keep off: `security.yml` is the advanced setup, both at once conflict |
| Add required checks: Dependency review, Container image scan (Trivy), Containers, Workflow audit | Rules > protect-main | to do |
| Code scanning merge protection (block on high or higher alerts) | Rules > protect-main > Require code scanning results | to do |
| Automatically delete head branches | General > Pull Requests | to do |
| Squash merge only, default message "PR title and description" | General > Pull Requests | to do |
| Wiki off (docs live in `docs/`) | General > Features | to do |
| Repository description and topics (still describe the old Expo/Firebase app) | About (gear icon on the Code tab) | to do |
