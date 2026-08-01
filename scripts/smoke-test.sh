#!/usr/bin/env bash
set -euo pipefail

BASE_URL="${1:-http://localhost:5169}"
BASE_URL="${BASE_URL%/}"

echo "Running smoke tests against ${BASE_URL}"

echo "Checking health endpoint..."
health_status="$(curl -s -o /dev/null -w "%{http_code}" "${BASE_URL}/health")"
if [[ "${health_status}" != "200" ]]; then
  echo "FAIL: /health returned ${health_status}"
  exit 1
fi
echo "PASS: /health"

echo "Checking portfolio homepage..."
home_status="$(curl -s -o /dev/null -w "%{http_code}" "${BASE_URL}/")"
if [[ "${home_status}" != "200" ]]; then
  echo "FAIL: / returned ${home_status}"
  exit 1
fi
echo "PASS: /"

echo "Checking blank chat validation..."
blank_status="$(curl -s -o /tmp/chat-blank.txt -w "%{http_code}" \
  -X POST "${BASE_URL}/api/about/ask" \
  -H "Content-Type: application/json" \
  -H "Origin: ${BASE_URL}" \
  -d '{"question":""}')"
if [[ "${blank_status}" != "400" ]]; then
  echo "FAIL: blank question returned ${blank_status}"
  cat /tmp/chat-blank.txt
  exit 1
fi
echo "PASS: blank question rejected with 400"

echo "Checking ask origin guard..."
forbidden_status="$(curl -s -o /tmp/chat-forbidden.txt -w "%{http_code}" \
  -X POST "${BASE_URL}/api/about/ask" \
  -H "Content-Type: application/json" \
  -d '{"question":"Who is Zaid?"}')"
if [[ "${forbidden_status}" != "403" ]]; then
  echo "FAIL: missing Origin returned ${forbidden_status} (expected 403)"
  cat /tmp/chat-forbidden.txt
  exit 1
fi
echo "PASS: missing Origin rejected with 403"

if [[ -n "${OPENAI_API_KEY:-}" ]]; then
  echo "Checking chat endpoint with OpenAI key..."
  chat_status="$(curl -s -o /tmp/chat-response.txt -w "%{http_code}" \
    -X POST "${BASE_URL}/api/about/ask" \
    -H "Content-Type: application/json" \
    -H "Origin: ${BASE_URL}" \
    -d '{"question":"Who is Zaid?"}')"
  if [[ "${chat_status}" != "200" ]]; then
    echo "FAIL: chat request returned ${chat_status}"
    cat /tmp/chat-response.txt
    exit 1
  fi
  if ! grep -qi "zaid" /tmp/chat-response.txt; then
    echo "WARN: chat response did not mention Zaid"
    cat /tmp/chat-response.txt
  else
    echo "PASS: chat endpoint returned a profile-grounded response"
  fi
else
  echo "SKIP: chat endpoint live test (set OPENAI_API_KEY to enable)"
fi

echo "Smoke tests completed."
