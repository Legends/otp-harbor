#!/usr/bin/env bash
set -euo pipefail

if [[ "${GITHUB_REPOSITORY:-}" != Legends/otp-harbor ||
      "${GITHUB_REF:-}" != refs/heads/master ||
      "${GITHUB_EVENT_NAME:-}" != workflow_dispatch ||
      ! "${GITHUB_RUN_ID:-}" =~ ^[1-9][0-9]*$ ||
      ! "${GITHUB_RUN_ATTEMPT:-}" =~ ^[1-9][0-9]*$ ||
      -z "${GH_TOKEN:-}" ]]; then
    echo 'The metadata writer rehearsal requires a trusted dispatch and metadata credential.' >&2
    exit 1
fi

branch="automation/metadata-writer-probe-${GITHUB_RUN_ID}-${GITHUB_RUN_ATTEMPT}"
ref="refs/heads/$branch"
api="repos/$GITHUB_REPOSITORY"
marker="docs/release/metadata-writer-probe.txt"

gh auth setup-git
admin_role="$(gh api "$api" --jq '.permissions.admin == true')"
[[ "$admin_role" == true || "$admin_role" == false ]]
remote_ref="$(git ls-remote origin "$ref")"
if [[ -n "$remote_ref" || -e "$marker" ]]; then
    echo 'Probe branch or marker already exists.' >&2
    exit 1
fi
git config user.name 'github-actions[bot]'
git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
printf '%s\n' 'Temporary scoped metadata writer rehearsal.' > "$marker"
git add -- "$marker"
git commit -qm 'test: rehearse scoped release metadata writes [skip ci]'
probe_sha="$(git rev-parse HEAD)"

cleanup() {
    local original_status="$?" open_prs pr remote cleanup_status=0
    trap - EXIT
    set +e
    # Identify the draft by its unique probe branch even if creation timed out.
    open_prs="$(gh api --method GET "$api/pulls" -f state=open -f base=master \
        -f head="Legends:$branch" --jq ".[] | select(.draft and .head.sha == \"$probe_sha\") | .number")" || cleanup_status=1
    for pr in $open_prs; do
        if [[ "$pr" =~ ^[1-9][0-9]*$ ]]; then
            gh api --method PATCH "$api/pulls/$pr" -f state=closed --silent || cleanup_status=1
        else
            cleanup_status=1
        fi
    done
    remote="$(git ls-remote origin "$ref")" || cleanup_status=1
    if [[ -n "$remote" ]]; then
        if [[ "$remote" == "$probe_sha"$'\t'"$ref" ]]; then
            git push --quiet origin --delete "$branch" || cleanup_status=1
        else
            cleanup_status=1
        fi
    fi
    if (( cleanup_status != 0 )); then
        echo "Rehearsal cleanup needs inspection for $ref." >&2
        exit 1
    fi
    if (( original_status == 0 )); then
        {
            echo 'Scoped writer pushed a scratch branch, opened and closed its draft PR, and cleaned up the ref.'
            echo "GitHub reports repository administrator role for the credential: $admin_role."
        } >> "$GITHUB_STEP_SUMMARY"
    fi
    exit "$original_status"
}
trap cleanup EXIT

git push --quiet origin "HEAD:$ref"
pr="$(gh api --method POST "$api/pulls" \
    -f title='Rehearse release metadata writer' \
    -f body='Automated credential verification. This temporary draft is closed after the probe.' \
    -f head="$branch" -f base=master -F draft=true --jq '.number')"
[[ "$pr" =~ ^[1-9][0-9]*$ ]]
verified="$(gh api "$api/pulls/$pr" --jq ".draft and .state == \"open\" and .head.sha == \"$probe_sha\"")"
[[ "$verified" == true ]]
