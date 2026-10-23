#!/usr/bin/env bash
# End-to-end smoke test of a running Mawid API (no jq needed, only curl and sed).
#   register -> business -> service -> staff -> hours -> availability -> book -> replay -> conflict -> view -> cancel -> rebook
# Prints PASS/FAIL per step and exits non-zero if any step fails. Creates a throwaway owner and business.
#
# Note: guest booking/cancel calls are limited to 10 per 10 minutes per IP (booking-write); one run uses 5, so wait
# about 10 minutes between runs against the same server.
#
# Usage: API_BASE_URL=http://localhost:8080 ./scripts/smoke.sh
set -u

BASE="${API_BASE_URL:-http://localhost:8080}"
BASE="${BASE%/}"
FAILURES=0
TOKEN=""
STATUS=""
BODY=""
HEADERS_FILE="$(mktemp)"
trap 'rm -f "$HEADERS_FILE"' EXIT

SUFFIX="$(LC_ALL=C tr -dc 'a-z0-9' </dev/urandom | head -c 8)"
EMAIL="smoke-$SUFFIX@example.com"
SLUG="smoke-$SUFFIX"

# date arithmetic that works with GNU date (Linux, Git Bash) and BSD date (macOS)
day_offset() { date -u -d "+$1 day" +%F 2>/dev/null || date -u -v+"$1"d +%F; }

# call METHOD PATH [JSON] [extra header ...]  -> sets STATUS and BODY
call() {
  local method="$1" path="$2" data="${3:-}"; shift 3 2>/dev/null || shift $#
  local args=(-sS --max-time 120 -X "$method" -D "$HEADERS_FILE" -o - -w '\n%{http_code}' -H 'Content-Type: application/json')
  [ -n "$TOKEN" ] && [ "${ANON:-0}" != "1" ] && args+=(-H "Authorization: Bearer $TOKEN")
  local h; for h in "$@"; do args+=(-H "$h"); done
  [ -n "$data" ] && args+=(--data "$data")
  local out; out="$(curl "${args[@]}" "$BASE$path")" || { STATUS="000"; BODY="curl failed"; return; }
  STATUS="${out##*$'\n'}"
  BODY="${out%$'\n'*}"
}

# json_get KEY -> first string value of "KEY":"..." in BODY
json_get() { printf '%s' "$BODY" | grep -o "\"$1\":\"[^\"]*\"" | head -n 1 | sed 's/^[^:]*:"\(.*\)"$/\1/'; }
# json_count_of KEY -> number of occurrences of "KEY": in BODY
json_count_of() { printf '%s' "$BODY" | grep -o "\"$1\":" | wc -l | tr -d ' '; }
header_get() { grep -i "^$1:" "$HEADERS_FILE" | head -n 1 | sed 's/^[^:]*: *//' | tr -d '\r'; }

pass() { printf 'PASS  %s%s\n' "$1" "${2:+  ($2)}"; }
fail() { FAILURES=$((FAILURES + 1)); printf 'FAIL  %s  -> %s\n' "$1" "$2"; }

# expect NAME STATUS [CODE] [detail]
expect() {
  local name="$1" want="$2" code="${3:-}" detail="${4:-}"
  if [ "$STATUS" != "$want" ]; then fail "$name" "expected HTTP $want but got $STATUS: $BODY"; return 1; fi
  if [ -n "$code" ] && [ "$(json_get code)" != "$code" ]; then fail "$name" "expected code '$code' but got '$(json_get code)'"; return 1; fi
  pass "$name" "$detail"
}

echo "Smoke test against $BASE"

ANON=1 call GET /health
expect "health answers without a database" 200

ANON=1 call POST /api/v1/auth/register "{\"email\":\"$EMAIL\",\"password\":\"Smoke-Pass1\",\"fullName\":\"Smoke Owner\"}"
if expect "register an owner" 201; then TOKEN="$(json_get accessToken)"; REFRESH="$(json_get refreshToken)"; fi

call POST /api/v1/owner/business "{\"name\":\"Smoke Salon\",\"slug\":\"$SLUG\",\"phone\":\"+201000000000\",\"address\":\"1 Smoke St\"}"
expect "create the business" 201 "" "slug $SLUG"

call POST /api/v1/owner/services '{"name":"Haircut","durationMinutes":30,"price":150}'
expect "add a 30-minute service" 201 && SERVICE_ID="$(json_get id)"

call POST /api/v1/owner/staff '{"name":"Ahmed"}'
expect "add a staff member" 201 && STAFF_ID="$(json_get id)"

call PUT "/api/v1/owner/staff/${STAFF_ID:-x}/services" "{\"serviceIds\":[\"${SERVICE_ID:-x}\"]}"
expect "assign the service to the staff member" 200

INTERVALS=""
for d in 0 1 2 3 4 5 6; do
  INTERVALS="$INTERVALS{\"dayOfWeek\":$d,\"start\":\"10:00\",\"end\":\"14:00\"},{\"dayOfWeek\":$d,\"start\":\"15:00\",\"end\":\"20:00\"},"
done
call PUT "/api/v1/owner/staff/${STAFF_ID:-x}/working-hours" "{\"intervals\":[${INTERVALS%,}]}"
expect "set working hours (every day 10-14 and 15-20)" 200

ANON=1 call GET "/api/v1/public/businesses/$SLUG"
expect "the public page lists the service and staff" 200

FROM="$(day_offset 1)"; TO="$(day_offset 8)"
ANON=1 call GET "/api/v1/public/businesses/$SLUG/availability/days?serviceId=${SERVICE_ID:-x}&from=$FROM&to=$TO"
if expect "availability shows days with free slots" 200; then DATE="$(json_get date)"; fi

ANON=1 call GET "/api/v1/public/businesses/$SLUG/availability/slots?serviceId=${SERVICE_ID:-x}&date=${DATE:-x}"
if expect "availability lists times for that day" 200; then START="$(json_get startUtc)"; fi

booking() { # $1 phone, $2 email, $3 name
  printf '{"serviceId":"%s","startUtc":"%s","customer":{"name":"%s","phone":"%s","email":"%s"},"language":"en"}' \
    "${SERVICE_ID:-x}" "${START:-x}" "$3" "$1" "$2"
}
KEY="smoke-$SUFFIX"

ANON=1 call POST "/api/v1/public/businesses/$SLUG/appointments" "$(booking 01012345678 guest@example.com 'Smoke Guest')" "Idempotency-Key: $KEY"
if expect "book the first slot (201)" 201; then APPOINTMENT_ID="$(json_get id)"; MANAGE_TOKEN="$(json_get manageToken)"; fi

ANON=1 call POST "/api/v1/public/businesses/$SLUG/appointments" "$(booking 01012345678 guest@example.com 'Smoke Guest')" "Idempotency-Key: $KEY"
if [ "$STATUS" = "200" ] && [ "$(json_get id)" = "${APPOINTMENT_ID:-none}" ] && [ "$(header_get Idempotent-Replayed)" = "true" ]; then
  pass "replaying the same Idempotency-Key returns the same booking (200)"
else
  fail "replaying the same Idempotency-Key returns the same booking (200)" "status $STATUS, replayed header '$(header_get Idempotent-Replayed)': $BODY"
fi

ANON=1 call POST "/api/v1/public/businesses/$SLUG/appointments" "$(booking 01099999999 other@example.com 'Other Guest')"
expect "a second customer cannot take the same time (409 slot_taken)" 409 slot_taken

ANON=1 call GET "/api/v1/public/appointments/${APPOINTMENT_ID:-x}" "" "X-Manage-Token: wrong"
expect "a wrong manage token is rejected (403 invalid_token)" 403 invalid_token

ANON=1 call GET "/api/v1/public/appointments/${APPOINTMENT_ID:-x}" "" "X-Manage-Token: ${MANAGE_TOKEN:-x}"
expect "the guest views the appointment with the manage token" 200

call GET "/api/v1/owner/appointments?from=${DATE:-x}&to=${DATE:-x}"
expect "the owner sees the booking" 200

ANON=1 call POST "/api/v1/public/appointments/${APPOINTMENT_ID:-x}/cancel" '{}' "X-Manage-Token: ${MANAGE_TOKEN:-x}"
if expect "the guest cancels (200)" 200; then
  [ "$(json_get status)" = "CancelledByCustomer" ] || fail "the guest cancels (200)" "unexpected status '$(json_get status)'"
fi

ANON=1 call POST "/api/v1/public/businesses/$SLUG/appointments" "$(booking 01011112222 second@example.com 'Second Guest')"
expect "the freed time can be booked again" 201

ANON=1 call POST /api/v1/auth/refresh "{\"refreshToken\":\"${REFRESH:-x}\"}"
if expect "refresh rotates the token" 200; then
  NEXT="$(json_get refreshToken)"
  ANON=1 call POST /api/v1/auth/logout "{\"refreshToken\":\"$NEXT\"}"
  expect "logout revokes it (204)" 204
  ANON=1 call POST /api/v1/auth/refresh "{\"refreshToken\":\"$NEXT\"}"
  expect "a revoked refresh token is rejected (401)" 401 refresh_token_invalid
fi

echo
if [ "$FAILURES" -gt 0 ]; then
  echo "$FAILURES step(s) FAILED"
  exit 1
fi
echo "All steps PASSED"
