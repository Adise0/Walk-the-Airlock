# Shared by Scripts/*.sh. Source it; don't run it.

PROJECT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SIGNAL_DIR="$PROJECT_DIR/Library/DevBuild"
EVENTS_LOG="$PROJECT_DIR/Logs/build-events.log"
EDITOR_LOG="$(cygpath -u "${LOCALAPPDATA:-$HOME/AppData/Local}")/Unity/Editor/Editor.log"

if [[ -t 1 ]]; then
    C_RESET=$'\e[0m' C_DIM=$'\e[2m' C_RED=$'\e[31m' C_GREEN=$'\e[32m' C_YELLOW=$'\e[33m' C_CYAN=$'\e[36m'
else
    C_RESET='' C_DIM='' C_RED='' C_GREEN='' C_YELLOW='' C_CYAN=''
fi

note() { printf '%s%s%s\n' "$C_DIM" "$*" "$C_RESET"; }
warn() { printf '%s! %s%s\n' "$C_YELLOW" "$*" "$C_RESET"; }
err()  { printf '%s✖ %s%s\n' "$C_RED" "$*" "$C_RESET" >&2; }

# Prints one line of Logs/build-events.log ("kind<TAB>message"), written by the editor.
print_event() {
    local kind="$1" msg="$2"
    case "$kind" in
        build-start) printf '%s▶ %s%s\n' "$C_CYAN" "$msg" "$C_RESET" ;;
        build-ok)    printf '%s✔ %s%s\n' "$C_GREEN" "$msg" "$C_RESET" ;;
        build-fail|error) printf '%s✖ %s%s\n' "$C_RED" "$msg" "$C_RESET" ;;
        warn)        printf '%s! %s%s\n' "$C_YELLOW" "$msg" "$C_RESET" ;;
        *)           printf '%s\n' "$msg" ;;
    esac
}

file_size() {
    if [[ -f "$1" ]]; then stat -c %s "$1"; else echo 0; fi
}

EVENTS_OFFSET=0

# Ignore events written before now.
events_skip_existing() {
    EVENTS_OFFSET="$(file_size "$EVENTS_LOG")"
}

# Prints events appended since the last call. Calls on_event KIND MESSAGE for each, if defined.
events_poll() {
    local size chunk kind msg
    size="$(file_size "$EVENTS_LOG")"
    if (( size < EVENTS_OFFSET )); then EVENTS_OFFSET=0; fi
    if (( size == EVENTS_OFFSET )); then return 0; fi
    chunk="$(tail -c +"$((EVENTS_OFFSET + 1))" "$EVENTS_LOG" | head -c "$((size - EVENTS_OFFSET))")"
    EVENTS_OFFSET="$size"
    while IFS=$'\t' read -r kind msg; do
        [[ -n "$kind" ]] || continue
        print_event "$kind" "$msg"
        if declare -F on_event >/dev/null; then on_event "$kind" "$msg"; fi
    done <<< "$chunk"
}

# Prints the PID of a Unity editor (not batch mode) that has this project open, or nothing.
find_open_editor() {
    local win_path fwd_path
    win_path="$(cygpath -w "$PROJECT_DIR")"
    fwd_path="$(cygpath -m "$PROJECT_DIR")"
    powershell.exe -NoProfile -Command \
        "(Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | Where-Object { (\$_.CommandLine -like '*$win_path*' -or \$_.CommandLine -like '*$fwd_path*') -and \$_.CommandLine -notlike '*-batchmode*' } | Select-Object -First 1).ProcessId" \
        | tr -d '\r'
}

# Prints the Unity.exe path: $UNITY_EXE, or the Hub install matching ProjectSettings/ProjectVersion.txt.
find_unity_exe() {
    if [[ -n "${UNITY_EXE:-}" ]]; then
        echo "$UNITY_EXE"
        return
    fi
    local version
    version="$(sed -n 's/^m_EditorVersion: //p' "$PROJECT_DIR/ProjectSettings/ProjectVersion.txt" | tr -d '\r')"
    echo "/c/Program Files/Unity/Hub/Editor/$version/Editor/Unity.exe"
}
