#!/usr/bin/env bash
# Post-deploy checks against a running site. Prints PASS or FAIL per line and exits 1 if anything failed.
# Usage: infra/prod/post-deploy-check.sh https://example.com
# Only reads public pages; it creates no accounts and sends no mail.
set -uo pipefail
BASE="${1:-}"
[ -n "$BASE" ] || { echo "Usage: $0 https://your-domain"; exit 2; }
BASE="${BASE%/}"
FAILED=0

pass() { echo "PASS  $1"; }
fail() { echo "FAIL  $1"; FAILED=1; }
get()  { curl -sS -m 15 -o /dev/null -w '%{http_code}' "$@" 2>/dev/null; true; }
head_of() { curl -sS -m 15 -D - -o /dev/null "$@" 2>/dev/null | tr -d '\r'; }

[ "$(get "$BASE/en")" = 200 ] && pass "home page answers 200" || fail "home page does not answer 200"
[ "$(get "$BASE/api/v1/auth/pilot")" = 200 ] && pass "API reachable through the proxy" || fail "API not reachable at /api/v1/auth/pilot"
[ "$(get "$BASE/en/catalog")" = 200 ] && pass "catalog page answers 200" || fail "catalog page does not answer 200"
[ "$(get "$BASE/robots.txt")" = 200 ] && pass "robots.txt present" || fail "robots.txt missing"
[ "$(get "$BASE/sitemap.xml")" = 200 ] && pass "sitemap.xml present" || fail "sitemap.xml missing"

case "$BASE" in
  https://*)
    HTTP="http://${BASE#https://}"
    code=$(get "$HTTP/en")
    { [ "$code" = 301 ] || [ "$code" = 308 ] || [ "$code" = 302 ] || [ "$code" = 307 ]; } && pass "plain HTTP redirects to HTTPS" || fail "plain HTTP does not redirect (got $code)"
    ;;
  *) fail "base address is not https" ;;
esac

H=$(head_of "$BASE/en")
for name in strict-transport-security x-content-type-options content-security-policy referrer-policy; do
  echo "$H" | grep -qi "^$name:" && pass "header $name set" || fail "header $name missing"
done
echo "$H" | grep -qi "^content-security-policy:.*unsafe-inline" && fail "CSP allows unsafe-inline" || pass "CSP has no unsafe-inline"
echo "$H" | grep -qi "^server:.*\(kestrel\|express\)" && fail "server header names the framework" || pass "server header does not name the framework"

for path in /.env /.git/config /appsettings.json /api/v1/admin/users; do
  c=$(get "$BASE$path")
  case "$c" in 200) fail "$path is reachable (200)" ;; *) pass "$path not served (got $c)" ;; esac
done

c=$(get "$BASE/api/v1/me")
{ [ "$c" = 401 ] || [ "$c" = 403 ]; } && pass "signed-out /me is refused ($c)" || fail "/me did not refuse a signed-out caller (got $c)"

c=$(get "$BASE/api/v1/admin/invitations")
{ [ "$c" = 401 ] || [ "$c" = 403 ]; } && pass "signed-out admin API is refused ($c)" || fail "admin API did not refuse a signed-out caller (got $c)"

echo
[ "$FAILED" = 0 ] && echo "All checks passed." || echo "Some checks failed."
exit "$FAILED"
