#!/usr/bin/env bash
# Runs the dev server for the Unity editor. Leave it running in a terminal: when you press
# Play, the editor rebuilds the server if needed and this script (re)starts it, printing the
# build progress and the server's log here.
#
# Usage: Scripts/dev-server.sh [-v] [-- extra server args]
#   -v, --verbose   also stream the editor's full log while a build runs
# Stop with Ctrl+C (stops the server too).
set -uo pipefail

source "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"

VERBOSE=0
while (($#)); do
    case "$1" in
        -v|--verbose) VERBOSE=1 ;;
        -h|--help) sed -n '2,8p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
        --) shift; break ;;
        *) err "Unknown option: $1"; exit 2 ;;
    esac
    shift
done
SERVER_ARGS=("$@")

ALIVE="$SIGNAL_DIR/supervisor.alive"
REQUEST="$SIGNAL_DIR/server.request"
SERVER_LOG="$PROJECT_DIR/Logs/dev-server.log"

SERVER_PID=""
SERVER_EXE=""
LOG_TAIL_PID=""
BUILD_TAIL_PID=""

stop_log_tail() {
    if [[ -n "$LOG_TAIL_PID" ]]; then kill "$LOG_TAIL_PID" 2>/dev/null; fi
    LOG_TAIL_PID=""
}

stop_server() {
    if [[ -n "$SERVER_PID" ]] && kill -0 "$SERVER_PID" 2>/dev/null; then
        kill "$SERVER_PID" 2>/dev/null
        wait "$SERVER_PID" 2>/dev/null
        note "Server stopped."
    fi
    SERVER_PID=""
    SERVER_EXE=""
    stop_log_tail
}

start_server() {
    local exe_win="$1" exe
    exe="$(cygpath -u "$exe_win")"
    stop_server
    if [[ ! -f "$exe" ]]; then
        err "Server exe not found: $exe_win"
        return
    fi
    mkdir -p "$(dirname "$SERVER_LOG")"
    : > "$SERVER_LOG"
    printf '%s▶ Starting %s%s\n' "$C_CYAN" "${exe#"$PROJECT_DIR"/}" "$C_RESET"
    # A Windows console app started from Git Bash may not write to this terminal, so it logs
    # to a file that we follow instead.
    "$exe" -batchmode -nographics -logFile "$(cygpath -w "$SERVER_LOG")" "${SERVER_ARGS[@]}" &
    SERVER_PID=$!
    SERVER_EXE="$exe_win"
    tail -n +1 -F --pid="$SERVER_PID" "$SERVER_LOG" 2>/dev/null &
    LOG_TAIL_PID=$!
}

check_server() {
    if [[ -n "$SERVER_PID" ]] && ! kill -0 "$SERVER_PID" 2>/dev/null; then
        wait "$SERVER_PID" 2>/dev/null
        warn "Server exited (code $?). Press Play in the editor to start it again."
        SERVER_PID=""
        SERVER_EXE=""
        stop_log_tail
    fi
}

handle_request() {
    [[ -f "$REQUEST" ]] || return 0
    local lines=()
    mapfile -t lines < "$REQUEST" 2>/dev/null || return 0
    rm -f "$REQUEST"
    local mode="${lines[0]:-}" exe="${lines[1]:-}"
    mode="${mode%$'\r'}"
    exe="${exe%$'\r'}"
    [[ -n "$exe" ]] || return 0
    if [[ "$mode" == restart || -z "$SERVER_PID" || "$exe" != "$SERVER_EXE" ]]; then
        start_server "$exe"
    fi
}

# Called by events_poll for each editor event.
on_event() {
    (( VERBOSE )) || return 0
    case "$1" in
        build-start)
            if [[ -z "$BUILD_TAIL_PID" ]]; then
                tail -n 0 -F "$EDITOR_LOG" 2>/dev/null &
                BUILD_TAIL_PID=$!
            fi
            ;;
        build-ok|build-fail)
            if [[ -n "$BUILD_TAIL_PID" ]]; then kill "$BUILD_TAIL_PID" 2>/dev/null; fi
            BUILD_TAIL_PID=""
            ;;
    esac
}

cleanup() {
    stop_server
    if [[ -n "$BUILD_TAIL_PID" ]]; then kill "$BUILD_TAIL_PID" 2>/dev/null; fi
    rm -f "$ALIVE"
}
trap cleanup EXIT
trap 'exit 130' INT TERM

mkdir -p "$SIGNAL_DIR"
rm -f "$REQUEST" # Left over from an earlier session.
events_skip_existing

note "Dev server supervisor running. Press Play in the Unity editor; Ctrl+C here to stop."
while true; do
    touch "$ALIVE"
    events_poll
    handle_request
    check_server
    sleep 0.5
done
