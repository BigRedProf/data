#!/usr/bin/env bash
# Runs the wake script embedded in cj-wake.yml. No network and no real secret:
# curl is a fake on PATH, and the only token is a fixture the script must not print.
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
workflow="$root/.github/workflows/cj-wake.yml"
fixture='fixture-not-a-secret'
webhook='https://api2.cursor.sh/automations/webhook/9e18b787-e558-5167-a556-2cd9ec9049c6'
bot='chatgpt-codex-connector[bot]'

script="$(mktemp)"
python3 - "$workflow" "$script" << 'PY'
import pathlib, sys, textwrap
text = pathlib.Path(sys.argv[1]).read_text()
start = text.find("# cj-wake-script\n")
end = text.find("# end-cj-wake-script\n")
if start < 0 or end < 0 or end <= start:
    sys.exit("cj-wake.yml is missing the wake script markers")
body = text[start + len("# cj-wake-script\n"):end]
pathlib.Path(sys.argv[2]).write_text(textwrap.dedent(body))
PY

fake_dir="$(mktemp -d)"
trap 'rm -rf "$fake_dir" "$script"' EXIT
export WEBHOOK="$webhook"
cat > "$fake_dir/curl" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail
secret="${EXPECT_SECRET:?}"
for arg in "$@"; do
  case "$arg" in
    *"$secret"*) exit 4 ;;
  esac
done
header_ok=0
prev=""
for arg in "$@"; do
  if [ "$prev" = "-H" ]; then
    case "$arg" in
      @*)
        header_file="${arg#@}"
        expected="$(printf 'Authorization: Bearer %s\n' "$secret")"
        actual="$(cat "$header_file")"
        if [ "$actual" != "$expected" ]; then
          exit 5
        fi
        header_ok=1
        ;;
    esac
  fi
  prev="$arg"
done
if [ "$header_ok" -ne 1 ]; then
  exit 6
fi
last="${*: -1}"
if [ "$last" != "${WEBHOOK:?}" ]; then
  exit 7
fi
mkdir -p "$CURL_DIR"
n=1
while [ -e "$CURL_DIR/body.$n" ]; do
  n=$((n + 1))
done
cat > "$CURL_DIR/body.$n"
printf '%s\n' "$@" > "$CURL_DIR/args.$n"
exit 0
EOF
chmod +x "$fake_dir/curl"

marker() {
  # $1 = code_review status, $2 = sha
  printf '<!-- codex-review-state:v1 {"code_review":{"commit_sha":"%s","has_any_findings":false,"has_unresolved_findings":false,"status":"%s"},"security_review":{"commit_sha":null,"has_any_findings":null,"has_unresolved_findings":null,"status":null}} -->' "$2" "$1"
}

marker_spaced() {
  printf '<!-- codex-review-state:v1 {"code_review": {"commit_sha": "%s", "status": "%s"}, "security_review": {"status": null}} -->' "$2" "$1"
}

security_only() {
  printf '<!-- codex-review-state:v1 {"code_review":{"commit_sha":"%s","status":"running"},"security_review":{"commit_sha":"%s","status":"completed"}} -->' "$1" "$1"
}

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

# run_case name status posts event issue is_pr label_json url_json use_secret
# Remaining environment is whatever the caller exported into the subshell via the
# globals reset below.
run_case() {
  local name="$1" expect_status="$2" expect_posts="$3" expect_event="$4" expect_issue="$5"
  local expect_pr="$6" expect_label="$7" expect_url="$8" use_secret="$9"
  local out err status posts body
  local case_dir
  case_dir="$(mktemp -d)"
  out="$(mktemp)"
  err="$(mktemp)"
  set +e
  (
    unset CJ_WAKE_SECRET EXPECT_SECRET
    export PATH="$fake_dir:/usr/local/bin:/usr/bin:/bin"
    export CURL_DIR="$case_dir"
    export REPO=BigRedProf/data
    export SENT_AT=2026-12-11T00:00:00Z
    export ACTOR=tester
    export EVENT_NAME EVENT_ACTION IS_PULL_REQUEST LABEL COMMENT_URL COMMENTER
    export COMMENT_BODY PREVIOUS_BODY ISSUE_NUMBER
    export PULL_REQUESTS WORKFLOW_EVENT WORKFLOW_CONCLUSION WORKFLOW_PATH
    if [ "$use_secret" = "yes" ]; then
      export CJ_WAKE_SECRET="$fixture"
      export EXPECT_SECRET="$fixture"
    fi
    bash "$script"
  ) >"$out" 2>"$err"
  status=$?
  set -e
  if [ "$status" -ne "$expect_status" ]; then
    fail "$name: exit $status, expected $expect_status; stderr=$(cat "$err")"
  fi
  if [ -s "$out" ]; then
    fail "$name: stdout was not empty"
  fi
  if grep -F -q "$fixture" "$out" "$err"; then
    fail "$name: fixture secret appeared in script output"
  fi
  posts=0
  if compgen -G "$case_dir/body.*" > /dev/null; then
    posts="$(find "$case_dir" -name 'body.*' | wc -l | tr -d ' ')"
  fi
  if [ "$posts" -ne "$expect_posts" ]; then
    fail "$name: $posts posts, expected $expect_posts; stderr=$(cat "$err")"
  fi
  if [ "$expect_posts" -gt 0 ]; then
    for body in "$case_dir"/body.*; do
      if grep -F -q "$fixture" "$body" "$case_dir/args.${body##*.}"; then
        fail "$name: fixture secret appeared in the curl request"
      fi
      jq -e --arg event "$expect_event" --argjson issue "$expect_issue" \
        --argjson is_pr "$expect_pr" --argjson label "$expect_label" \
        --argjson url "$expect_url" \
        '
          .event == $event
          and .issue_number == $issue
          and .is_pull_request == $is_pr
          and .label == $label
          and .comment_url == $url
          and .repo == "BigRedProf/data"
          and .actor == "tester"
          and .sent_at == "2026-12-11T00:00:00Z"
          and ((. | keys | sort) == ["actor","comment_url","event","is_pull_request","issue_number","label","repo","sent_at"])
        ' "$body" > /dev/null || fail "$name: unexpected payload $(cat "$body")"
    done
  fi
  rm -rf "$case_dir" "$out" "$err"
}

reset() {
  EVENT_NAME='' EVENT_ACTION='' IS_PULL_REQUEST='' LABEL='' COMMENT_URL='' COMMENTER=''
  COMMENT_BODY='' PREVIOUS_BODY='' ISSUE_NUMBER=''
  PULL_REQUESTS='' WORKFLOW_EVENT='' WORKFLOW_CONCLUSION='' WORKFLOW_PATH=''
}

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENT_URL='https://github.com/BigRedProf/data/pull/109#issuecomment-1'
COMMENTER=$bot
PREVIOUS_BODY="$(marker running aaa111)"
COMMENT_BODY="$(marker completed bbb222)"
run_case "codex running to completed" 0 1 codex 109 true null '"https://github.com/BigRedProf/data/pull/109#issuecomment-1"' yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENT_URL='https://github.com/BigRedProf/data/pull/109#issuecomment-1'
COMMENTER=$bot
PREVIOUS_BODY="$(marker_spaced running aaa111)"
COMMENT_BODY="$(marker_spaced completed bbb222)"
run_case "codex spaced marker to completed" 0 1 codex 109 true null '"https://github.com/BigRedProf/data/pull/109#issuecomment-1"' yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENTER=$bot
PREVIOUS_BODY="$(marker completed aaa111)"
COMMENT_BODY="$(marker completed bbb222)"
run_case "already completed" 0 0 - 0 false null null yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENTER=$bot
PREVIOUS_BODY="$(marker running aaa111)"
COMMENT_BODY="$(marker running bbb222)"
run_case "non-completed status" 0 0 - 0 false null null yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENTER=$bot
PREVIOUS_BODY="$(marker running aaa111)"
COMMENT_BODY="$(security_only bbb222)"
run_case "security review completed" 0 0 - 0 false null null yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENTER=someone
PREVIOUS_BODY="$(marker running aaa111)"
COMMENT_BODY="$(marker completed bbb222)"
run_case "non-Codex comment" 0 0 - 0 false null null yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENTER=$bot
PREVIOUS_BODY='Running.'
COMMENT_BODY='Codex finished, no marker.'
run_case "missing marker" 0 0 - 0 false null null yes

reset
EVENT_NAME=workflow_run
EVENT_ACTION=completed
IS_PULL_REQUEST=true
WORKFLOW_EVENT=pull_request
WORKFLOW_CONCLUSION=success
WORKFLOW_PATH=.github/workflows/dotnet.yml
PULL_REQUESTS='[{"number":109}]'
run_case "ci success" 0 1 ci 109 true null null yes

reset
EVENT_NAME=workflow_run
EVENT_ACTION=completed
IS_PULL_REQUEST=true
WORKFLOW_EVENT=pull_request
WORKFLOW_CONCLUSION=failure
WORKFLOW_PATH=.github/workflows/dotnet.yml
PULL_REQUESTS='[{"number":109}]'
run_case "ci failure" 0 1 ci 109 true null null yes

reset
EVENT_NAME=workflow_run
EVENT_ACTION=completed
WORKFLOW_EVENT=pull_request
WORKFLOW_CONCLUSION=success
WORKFLOW_PATH=.github/workflows/dotnet.yml
PULL_REQUESTS='[]'
run_case "ci without pull_requests" 0 0 - 0 false null null yes

reset
EVENT_NAME=workflow_run
EVENT_ACTION=completed
WORKFLOW_EVENT=pull_request
WORKFLOW_CONCLUSION=success
WORKFLOW_PATH=.github/workflows/dotnet.yml
PULL_REQUESTS=null
run_case "ci null pull_requests" 0 0 - 0 false null null yes

reset
EVENT_NAME=workflow_run
EVENT_ACTION=completed
WORKFLOW_EVENT=push
WORKFLOW_CONCLUSION=success
WORKFLOW_PATH=.github/workflows/dotnet.yml
PULL_REQUESTS='[{"number":109}]'
run_case "non-pull_request workflow_run" 0 0 - 0 false null null yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENTER=$bot
PREVIOUS_BODY="$(marker running aaa111)"
COMMENT_BODY="$(marker completed bbb222)"
run_case "missing secret" 1 0 - 0 false null null no

reset
EVENT_NAME=issue_comment
EVENT_ACTION=edited
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENTER=$bot
COMMENT_BODY='<!-- codex-review-state:v1 {not json} -->'
run_case "unparseable marker" 1 0 - 0 false null null yes

reset
EVENT_NAME=issues
EVENT_ACTION=labeled
LABEL=owner:cj
ISSUE_NUMBER=33
run_case "owner label" 0 1 labeled 33 false '"owner:cj"' null yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=created
IS_PULL_REQUEST=true
ISSUE_NUMBER=109
COMMENT_URL='https://github.com/BigRedProf/data/pull/109#issuecomment-2'
COMMENTER=$bot
COMMENT_BODY="$(marker running aaa111)"
run_case "created Codex comment" 0 1 codex 109 true null '"https://github.com/BigRedProf/data/pull/109#issuecomment-2"' yes

reset
EVENT_NAME=workflow_run
EVENT_ACTION=completed
WORKFLOW_EVENT=pull_request
WORKFLOW_CONCLUSION=success
WORKFLOW_PATH=.github/workflows/cj-wake.yml
PULL_REQUESTS='[{"number":109}]'
run_case "wake workflow's own run" 0 0 - 0 false null null yes

echo "cj-wake decision tests passed"
