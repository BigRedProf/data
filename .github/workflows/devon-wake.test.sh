#!/usr/bin/env bash
# Runs the wake script embedded in devon-wake.yml. No network and no real secret:
# curl is a fake on PATH, and the only token is a fixture the script must not print.
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
workflow="$root/.github/workflows/devon-wake.yml"
fixture='fixture-not-a-secret'
webhook='https://api2.cursor.sh/automations/webhook/eaca5e5e-96d1-575b-921e-17aa2a418d65'

script="$(mktemp)"
python3 - "$workflow" "$script" << 'PY'
import pathlib, sys, textwrap
text = pathlib.Path(sys.argv[1]).read_text()
start = text.find("# devon-wake-script\n")
end = text.find("# end-devon-wake-script\n")
if start < 0 or end < 0 or end <= start:
    sys.exit("devon-wake.yml is missing the wake script markers")
body = text[start + len("# devon-wake-script\n"):end]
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
        if [ -n "${DEVON_WAKE_SECRET:-}" ]; then
          exit 8
        fi
        mode="$(stat -c %a "$header_file" 2>/dev/null || stat -f %Lp "$header_file")"
        if [ "$mode" != "600" ]; then
          exit 9
        fi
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

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

# run_case name status posts event issue handoff_id url label_json use_secret
run_case() {
  local name="$1" expect_status="$2" expect_posts="$3" expect_event="$4" expect_issue="$5"
  local expect_handoff="$6" expect_url="$7" expect_label="$8" use_secret="$9"
  local out err status posts body
  local case_dir
  case_dir="$(mktemp -d)"
  out="$(mktemp)"
  err="$(mktemp)"
  set +e
  (
    unset DEVON_WAKE_SECRET EXPECT_SECRET
    export PATH="$fake_dir:/usr/local/bin:/usr/bin:/bin"
    export CURL_DIR="$case_dir"
    export REPO=BigRedProf/data
    export ACTOR=tester
    export EVENT_NAME EVENT_ACTION IS_PULL_REQUEST LABEL LABEL_ID
    export ISSUE_UPDATED_AT ISSUE_URL COMMENT_ID COMMENT_URL COMMENT_BODY ISSUE_NUMBER
    if [ "$use_secret" = "yes" ]; then
      export DEVON_WAKE_SECRET="$fixture"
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
        --arg handoff "$expect_handoff" --arg url "$expect_url" --argjson label "$expect_label" \
        '
          .event == $event
          and .issue == $issue
          and .handoff_id == $handoff
          and .handoff_url == $url
          and .label == $label
          and .repo == "BigRedProf/data"
          and .actor == "tester"
          and ((. | keys | sort) == ["actor","event","handoff_id","handoff_url","issue","label","repo"])
        ' "$body" > /dev/null || fail "$name: unexpected payload $(cat "$body")"
    done
  fi
  if [ "$use_secret" = "no" ] && [ "$expect_status" -eq 0 ] && [ "$expect_posts" -eq 0 ]; then
    if ! grep -F -q "DEVON_WAKE_SECRET isn't set; not waking." "$err"; then
      fail "$name: missing empty-secret notice; stderr=$(cat "$err")"
    fi
  fi
  rm -rf "$case_dir" "$out" "$err"
}

reset() {
  EVENT_NAME='' EVENT_ACTION='' IS_PULL_REQUEST='' LABEL='' LABEL_ID=''
  ISSUE_UPDATED_AT='' ISSUE_URL='' COMMENT_ID='' COMMENT_URL='' COMMENT_BODY='' ISSUE_NUMBER=''
}

reset
EVENT_NAME=issues
EVENT_ACTION=labeled
LABEL=owner:devon
LABEL_ID=4242
ISSUE_NUMBER=33
ISSUE_URL='https://github.com/BigRedProf/data/issues/33'
ISSUE_UPDATED_AT='2026-12-12T06:17:00Z'
run_case "owner label" 0 1 labeled 33 'owner:devon2026-12-12T06:17:00Z' 'https://github.com/BigRedProf/data/issues/33' '"owner:devon"' yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=created
IS_PULL_REQUEST=false
ISSUE_NUMBER=33
COMMENT_ID=99
COMMENT_URL='https://github.com/BigRedProf/data/issues/33#issuecomment-99'
COMMENT_BODY='Done. Next owner: owner:devon'
run_case "handoff comment" 0 1 comment 33 99 'https://github.com/BigRedProf/data/issues/33#issuecomment-99' null yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=created
IS_PULL_REQUEST=false
ISSUE_NUMBER=33
COMMENT_ID=100
COMMENT_URL='https://github.com/BigRedProf/data/issues/33#issuecomment-100'
COMMENT_BODY=$'Shipped.\nNext owner: owner:devon\n—Devon'
run_case "devon's own comment" 0 0 - 0 '' '' null yes

reset
EVENT_NAME=issue_comment
EVENT_ACTION=created
IS_PULL_REQUEST=true
ISSUE_NUMBER=33
COMMENT_ID=101
COMMENT_URL='https://github.com/BigRedProf/data/pull/40#issuecomment-101'
COMMENT_BODY='Next owner: owner:devon'
run_case "pull request comment" 0 0 - 0 '' '' null yes

reset
EVENT_NAME=issues
EVENT_ACTION=labeled
LABEL=owner:devon
LABEL_ID=7
ISSUE_NUMBER=33
ISSUE_URL='https://github.com/BigRedProf/data/issues/33'
run_case "missing secret" 0 0 - 0 '' '' null no

echo "devon-wake decision tests passed"
