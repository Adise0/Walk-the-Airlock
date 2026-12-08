#!/usr/bin/env bash
# Clean-builds the release server and client for the current version (Player Settings), then
# bumps the patch version. Builds through the open Unity editor, or in batch mode if it's closed.
#
# Usage: Scripts/release.sh [-n] [--force] [-v]
#   -n, --no-bump   keep the version (bump minor/major yourself in Player Settings)
#   --force         rebuild a version that already has release builds
#   -v, --verbose   stream the full Unity log
# Override the editor with UNITY_EXE=/path/to/Unity.exe.
set -uo pipefail

source "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"

BUMP=1
FORCE=0
VERBOSE=0
while (($#)); do
    case "$1" in
        -n|--no-bump) BUMP=0 ;;
        --force) FORCE=1 ;;
        -v|--verbose) VERBOSE=1 ;;
        -h|--help) sed -n '2,9p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) err "Unknown option: $1"; exit 2 ;;
    esac
    shift
done

REQUEST="$SIGNAL_DIR/release.request"
RESULT="$SIGNAL_DIR/release.result"
LOG_TAIL_PID=""
UNITY_PID=""

cleanup() {
    if [[ -n "$LOG_TAIL_PID" ]]; then kill "$LOG_TAIL_PID" 2>/dev/null; fi
    rm -f "$REQUEST"
}
trap cleanup EXIT
trap 'exit 130' INT TERM

follow_log() {
    if (( VERBOSE )); then
        tail -n 0 -F "$1" 2>/dev/null &
        LOG_TAIL_PID=$!
    fi
}

mkdir -p "$SIGNAL_DIR"
events_skip_existing

EDITOR_PID="$(find_open_editor)"
if [[ -n "$EDITOR_PID" ]]; then
    note "Unity editor (PID $EDITOR_PID) has the project open; releasing through it."
    rm -f "$RESULT"
    {
        (( BUMP )) || echo no-bump
        (( FORCE )) && echo force
        true
    } > "$REQUEST.tmp"
    mv "$REQUEST.tmp" "$REQUEST"
    follow_log "$EDITOR_LOG"

    waited=0
    while [[ -f "$REQUEST" ]]; do
        if (( waited == 10 )); then
            warn "Waiting for the editor: exit Play mode, let it finish compiling, and close any dialog."
        fi
        if (( waited >= 300 )); then
            err "The editor didn't pick up the release request within 5 minutes."
            exit 1
        fi
        sleep 1
        ((waited++))
    done

    checks=0
    until [[ -f "$RESULT" ]]; do
        events_poll
        if (( ++checks % 5 == 0 )) && ! tasklist //FI "PID eq $EDITOR_PID" //NH 2>/dev/null | grep -qi unity; then
            events_poll
            err "The editor closed before the release finished."
            exit 1
        fi
        sleep 1
    done
    events_poll
    OUTCOME="$(head -n 1 "$RESULT" | tr -d '\r')"
    rm -f "$RESULT"
    [[ "$OUTCOME" == succeeded ]] || exit 1
    exit 0
fi

UNITY="$(find_unity_exe)"
if [[ ! -f "$UNITY" ]]; then
    err "Unity editor not found at: $UNITY"
    err "Set UNITY_EXE to your Unity.exe path."
    exit 1
fi

UNITY_LOG="$PROJECT_DIR/Logs/release-unity.log"
mkdir -p "$(dirname "$UNITY_LOG")"
: > "$UNITY_LOG"
note "Editor isn't open; releasing in batch mode (log: Logs/release-unity.log)."

ARGS=(-batchmode -nographics -quit
    -projectPath "$(cygpath -w "$PROJECT_DIR")"
    -executeMethod DevBuild.Builder.ReleaseFromCommandLine
    -logFile "$(cygpath -w "$UNITY_LOG")")
(( BUMP )) || ARGS+=(-noBump)
(( FORCE )) && ARGS+=(-force)

"$UNITY" "${ARGS[@]}" &
UNITY_PID=$!
follow_log "$UNITY_LOG"

while kill -0 "$UNITY_PID" 2>/dev/null; do
    events_poll
    sleep 1
done
wait "$UNITY_PID"
CODE=$?
events_poll

if (( CODE != 0 )); then
    err "Release failed (Unity exit code $CODE). Full log: Logs/release-unity.log"
    exit 1
fi
