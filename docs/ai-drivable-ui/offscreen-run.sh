#!/usr/bin/env bash
#
# Runs one command on an X display of its own that is on no screen, so that a window it opens covers nothing and takes
# no focus. The display is TigerVNC's Xvnc with the openbox window manager, and it ends with the command.
#
#   offscreen-run.sh [options] -- <command> [arguments]
#
#   --env NAME        give the command this variable of the caller's, when it is set
#   --env NAME=VALUE  give the command this variable with this value
#   --size WxH        the screen's size; 1920x1200 without it
#   --out FOLDER      keep the logs there: the server's, the window manager's, the viewer's, the session's, display.txt,
#                     which names the display and its processes, refused.log, the requests to open something, and
#                     asked.log, every request made of the run's D-Bus session
#   --watch           show the display in a window on the caller's own, which can only look
#   --no-manager      no window manager, to see what needs one
#   --help            this text
#
# The command's environment is built, not inherited, so that nothing of the caller's desktop leaks in. It holds HOME,
# PATH and LANG as the caller has them, DISPLAY and XAUTHORITY of the new display, XDG_RUNTIME_DIR and
# DBUS_SESSION_BUS_ADDRESS of the run's own, WAYLAND_DISPLAY empty, since a program that finds it unset looks for the
# desktop's own compositor, OFFSCREEN_DISPLAY, which is DISPLAY again, so that a program can tell this display from one
# it was only told is off screen, and what --env names. An Avalonia 12.1.3 application logs a warning at every start without
# SESSION_MANAGER, whatever AVALONIA_X11_USE_SESSION_MANAGEMENT says: give it with --env SESSION_MANAGER, and the key
# to the caller's session manager is copied in and named by ICEAUTHORITY.
#
# PATH begins with stand-ins for xdg-open, open, gnome-open, kfmclient, sensible-browser and x-www-browser, which would
# open a file, a folder or a link on the caller's desktop. Each writes down the request and refuses it, and the run says
# so at its end. A browser or gio started by its own name is not one of them, and shares the caller's home.
#
# The run has a D-Bus session of its own, which can start one service: the accessibility bus, with a home of its own.
# So a program's notification, file dialog or setting cannot reach the caller's desktop: the service it asks for is not
# there, and a toolkit that can draws the dialog itself, on this display. Every request is in asked.log, and the run
# names at its end what was asked of any service but the four an Avalonia application asks at every start.
#
# The pointer waits in the bottom left corner. A display starts with it in the middle of the screen, where it lights up
# whatever opens under it.
#
# No other user can reach the display. It has no network port, it takes only a program that knows its cookie, and that
# is in a private folder under XDG_RUNTIME_DIR. The viewers' socket is there too, and without --watch no viewer can use
# it at all. With --watch the server ignores a viewer's keys, pointer, clipboard and resizing.
#
# Exit: the command's own code; 2 for an argument that is wrong; 4 when the display failed: something it needs is
# missing, it did not start, or its server, window manager or D-Bus session was gone when the command ended. 129, 130 or
# 143 when its terminal closed or it was interrupted or terminated. A failure of its own is a FAIL line on standard
# error, which tells a 2 or a 4 of its own from the command's.
#
# A launcher killed outright takes the server, the window manager, the session and the command with it, and leaves its
# private folder behind. Terminating it alone waits for the command to end: signal its process group, as Ctrl+C does.
#
# Linux only: it needs setpriv, to tie the display to this process, and /proc. On Debian its packages are
# tigervnc-standalone-server, openbox, xauth, x11-xserver-utils, x11-utils, xdotool, util-linux, dbus-daemon, dbus-bin
# and at-spi2-core, and for --watch tigervnc-viewer.

set -eEu -o pipefail

if [ -t 2 ]; then cRed=$'\033[31m' cYellow=$'\033[33m' cGrey=$'\033[90m' cOff=$'\033[0m'; else cRed='' cYellow='' cGrey='' cOff=''; fi
note() { printf '%s..    %s%s\n' "$cGrey" "$*" "$cOff" >&2; }
warn() { printf '%swarn  %s%s\n' "$cYellow" "$*" "$cOff" >&2; }
stop() { local code="$1"; shift; printf '%sFAIL  %s%s\n' "$cRed" "$*" "$cOff" >&2; exit "$code"; }

# ----------------------------------------------------------------------------------------------------- the arguments

out='' size='1920x1200' manager='openbox' watch='' given=()
while [ $# -gt 0 ]; do
    case "$1" in
        --env|--size|--out)
            [ $# -gt 1 ] && [ "$2" != -- ] || stop 2 "$1 needs a value; --help lists the options."
            case "$1" in --env) given+=("$2") ;; --size) size="$2" ;; --out) out="$2" ;; esac
            shift 2 ;;
        --watch) watch=yes; shift ;;
        --no-manager) manager=''; shift ;;
        --help) awk 'NR > 2 && !/^#/ { exit } NR > 2 { sub(/^# ?/, ""); print }' "${BASH_SOURCE[0]}"; exit 0 ;;
        --) shift; break ;;
        *) stop 2 "'$1' is not an option; --help lists them, and the command comes after --." ;;
    esac
done
[ $# -gt 0 ] || stop 2 'there is no command: it comes after --.'
case "$size" in
    *[!0-9x]*|x*|*x|*x*x*) stop 2 "--size is '$size', which is not a width and a height such as 1920x1200." ;;
    *x*) ;;
    *) stop 2 "--size is '$size', which is not a width and a height such as 1920x1200." ;;
esac

passed=() path="$PATH" login=''
take() { case "$1" in PATH=*) path="${1#PATH=}" ;; *) passed+=("$1") ;; esac; case "$1" in SESSION_MANAGER=?*) login=yes ;; esac; }
for item in ${given[@]+"${given[@]}"}; do
    case "${item%%=*}" in
        ''|[0-9]*|*[!A-Za-z0-9_]*) stop 2 "--env is '$item', which names no variable." ;;
        DISPLAY|XAUTHORITY|WAYLAND_DISPLAY|XDG_RUNTIME_DIR|DBUS_SESSION_BUS_ADDRESS|OFFSCREEN_DISPLAY) stop 2 "--env is '$item', which is the display's own to set." ;;
    esac
    case "$item" in
        *=*) take "$item" ;;
        # From the environment this script was started with, so that a name it uses itself is not mistaken for one.
        *) while IFS= read -r -d '' entry; do case "$entry" in "$item="*) take "$entry" ;; esac; done < "/proc/$$/environ" ;;
    esac
done

# ----------------------------------------------------------------------------------------------------- what it needs

need() { command -v "$1" > /dev/null || stop 4 "$1 is missing: --help names the packages."; }
server="$(command -v Xtigervnc || command -v Xvnc || true)"
[ -n "$server" ] || need Xtigervnc
for tool in xauth mcookie xrdb xprop xdotool setpriv setsid dbus-daemon dbus-monitor dbus-send; do need "$tool"; done
accessibility=''
IFS=: read -r -a folders <<< "${XDG_DATA_DIRS:-/usr/local/share:/usr/share}"
for folder in "${folders[@]}"; do
    if [ -z "$accessibility" ] && [ -f "$folder/dbus-1/services/org.a11y.Bus.service" ]; then accessibility="$folder/dbus-1/services/org.a11y.Bus.service"; fi
done
[ -n "$accessibility" ] || stop 4 "the accessibility service, org.a11y.Bus, is missing: --help names the packages."
[ -z "$manager" ] || need "$manager"
if [ -n "$watch" ]; then
    need xtigervncviewer
    [ -n "${DISPLAY:-}" ] || stop 4 'there is no display here to watch on: DISPLAY is not set.'
fi

logs=''
if [ -n "$out" ]; then
    mkdir -p -- "$out" && logs="$(CDPATH='' cd -- "$out" && pwd)" && [ -w "$logs" ] || stop 2 "--out is '$out', which is no folder it can write to."
    rm -f "$logs/display.txt"
fi

# ----------------------------------------------------------------------------------------------------- the end

private='' serverPid='' managerPid='' viewerPid='' sessionPid='' recorderPid=''
end() {
    # Asks one of this run's own processes to end, and after five seconds ends it.
    [ -n "$1" ] || return 0
    kill -TERM "$1" 2> /dev/null || return 0
    local tries=0
    while kill -0 "$1" 2> /dev/null && [ "$tries" -lt 50 ]; do sleep 0.1; tries=$((tries + 1)); done
    kill -KILL "$1" 2> /dev/null || true
}
# A second Ctrl+C would stop the clean-up part way, so it is not heard from here on.
finish() {
    trap '' INT TERM HUP; trap - EXIT; set +e
    end "$viewerPid"; end "$managerPid"; end "$serverPid"; end "$recorderPid"; end "$sessionPid"
    # The accessibility service ends by itself once the session has, and may write to its folder until then.
    [ -z "$private" ] || rm -rf "$private" 2> /dev/null || { sleep 1; rm -rf "$private"; }
}
trap finish EXIT
trap 'exit 129' HUP
trap 'exit 130' INT
trap 'exit 143' TERM

private="$(mktemp -d "${XDG_RUNTIME_DIR:-${TMPDIR:-/tmp}}/offscreen-run.XXXXXX")" || stop 4 'there is nowhere to keep the display private.'
[ -n "$logs" ] || logs="$private/logs"
mkdir -p "$logs" "$private/bin" "$private/config" "$private/cache" "$private/home" "$private/services"
mkdir -m 700 "$private/run"

# ----------------------------------------------------------------------------------------------------- the stand-ins

: > "$logs/refused.log"
for name in xdg-open open gnome-open kfmclient sensible-browser x-www-browser; do
    {
        printf '%s\n' '#!/usr/bin/env bash'
        printf 'printf "%%s\\n" "%s $*" >> %q\n' "$name" "$logs/refused.log"
        printf '%s\n' 'exit 1'
    } > "$private/bin/$name"
    chmod 700 "$private/bin/$name"
done

# ----------------------------------------------------------------------------------------------------- the server

# The server takes every cookie in its file, whatever display the entry names, so it can start before its number is
# known. It will not start with neither a port nor a socket for viewers, so it has a socket in the private folder, and
# no viewer can use it unless one was asked for: the password it would want is never set.
cookie="$(mcookie)" || stop 4 'mcookie could not make a cookie.'
write_cookie() {
    # Through standard input: every user of the machine can read a process's arguments.
    printf 'add :%s . %s\n' "$2" "$cookie" | xauth -q -f "$1" source - 2>> "$logs/xauth.log" || stop 4 "xauth could not write a cookie: $(tail -1 "$logs/xauth.log")"
}
write_cookie "$private/server-auth" 0
security=VncAuth
[ -z "$watch" ] || security=None
: > "$private/number"
# --pdeathsig: the kernel ends what is started with this when this process ends, however it ends. sh looks first whether
# it has ended already, which setpriv would not notice.
tied=(setpriv --pdeathsig TERM sh -c '[ "$PPID" = "$0" ] && exec "$@"' $$)
env -i HOME="$private/home" PATH="$PATH" "${tied[@]}" "$server" -displayfd 3 -auth "$private/server-auth" -nolisten tcp -geometry "$size" -depth 24 -rendernode '' \
    -rfbport -1 -rfbunixpath "$private/viewer" -rfbunixmode 0600 -SecurityTypes "$security" \
    -AcceptKeyEvents=0 -AcceptPointerEvents=0 -AcceptCutText=0 -SendCutText=0 -SendPrimary=0 -SetPrimary=0 \
    -AcceptSetDesktopSize=0 3> "$private/number" > "$logs/server.log" 2>&1 &
serverPid=$!
disown "$serverPid"     # or bash would report its death itself, beside this script's own line
number='' tries=0
while [ "$tries" -lt 100 ]; do
    if read -r number < "$private/number" && [ -n "$number" ]; then break; fi
    kill -0 "$serverPid" 2> /dev/null || break
    sleep 0.1; tries=$((tries + 1))
done
[ -n "$number" ] || stop 4 "the display did not start: $(grep -v -F 'Xvnc TigerVNC' "$logs/server.log" | tail -2 | tr '\n' ' ')"
write_cookie "$private/auth" "$number"

world=(PATH="$private/bin:$path" LANG="${LANG:-C.UTF-8}" DISPLAY=":$number" XAUTHORITY="$private/auth" WAYLAND_DISPLAY=
    XDG_RUNTIME_DIR="$private/run" DBUS_SESSION_BUS_ADDRESS="unix:path=$private/run/bus" OFFSCREEN_DISPLAY=":$number")
[ -z "${HOME:-}" ] || world+=("HOME=$HOME")
if [ -n "$login" ]; then
    for key in "${ICEAUTHORITY:-}" "${XDG_RUNTIME_DIR:-}/ICEauthority" "${HOME:-}/.ICEauthority"; do
        [ -f "$key" ] || continue
        install -m 600 "$key" "$private/run/ICEauthority"
        world+=("ICEAUTHORITY=$private/run/ICEauthority")
        break
    done
fi
onDisplay() { env -i "${world[@]}" "$@"; }

printf 'Xft.dpi: 96\n' > "$private/resources"
onDisplay xrdb -nocpp -merge "$private/resources" 2> "$logs/xrdb.log" || stop 4 "xrdb could not set the display's scale: $(tail -1 "$logs/xrdb.log")"
onDisplay xdotool mousemove 0 "$((10#${size#*x} - 1))" 2> "$logs/pointer.log" || stop 4 "xdotool could not move the pointer out of the way: $(tail -1 "$logs/pointer.log")"

# ----------------------------------------------------------------------------------------------------- the session

# A session that could start every service would do more harm than one that can start none: an application's start alone
# brought up services that mounted folders this run could not remove, and a file dialog asks for changes to the desktop's
# stored settings, which a service started here would make.
cp "$accessibility" "$private/services/"
{
    printf '%s\n' '<!DOCTYPE busconfig PUBLIC "-//freedesktop//DTD D-Bus Bus Configuration 1.0//EN"' \
        ' "http://www.freedesktop.org/standards/dbus/1.0/busconfig.dtd">' '<busconfig><type>session</type><auth>EXTERNAL</auth>'
    printf '<listen>unix:path=%s</listen><servicedir>%s</servicedir>\n' "$private/run/bus" "$private/services"
    printf '%s\n' '<policy context="default"><allow send_destination="*" eavesdrop="true"/><allow eavesdrop="true"/><allow own="*"/></policy></busconfig>'
} > "$private/session.conf"
# HOME twice: env takes the last. setsid, so that a signal to this run's process group reaches neither the session nor
# the service it starts: a closed terminal's SIGHUP ended the service's parent and not its own bus, which nothing then
# ended. They end with the session, which this run ends.
env -i "${world[@]}" HOME="$private/home" "${tied[@]}" setsid dbus-daemon --config-file="$private/session.conf" --nofork --nopidfile > "$logs/session.log" 2>&1 &
sessionPid=$!
disown "$sessionPid"

# dbus-send sends a signal unless it is told a method call, which is what the recorder writes down.
request() { onDisplay dbus-send --session --type=method_call --dest=org.freedesktop.DBus / "$1" 2> /dev/null; }
tries=0
until request org.freedesktop.DBus.Peer.Ping; do
    [ "$tries" -lt 50 ] || stop 4 "the D-Bus session did not start: $(tail -2 "$logs/session.log" | tr '\n' ' ')"
    sleep 0.1; tries=$((tries + 1))
done
# The recorder needs no tie to this process: it ends with the session.
: > "$logs/asked.log"
env -i "${world[@]}" dbus-monitor --session "type='method_call'" >> "$logs/asked.log" 2>&1 &
recorderPid=$!
disown "$recorderPid"
recorded() {
    # Whether a request made now is written down, which takes both the session and its recorder.
    local tries=0
    while [ "$tries" -lt 50 ]; do
        request "offscreen.run.$1" || true
        ! grep -q -F "interface=offscreen.run; member=$1" "$logs/asked.log" || return 0
        sleep 0.1; tries=$((tries + 1))
    done
    return 1
}
recorded Start || stop 4 "what is asked of the D-Bus session could not be recorded: $(tail -2 "$logs/asked.log" | tr '\n' ' ')"

# ----------------------------------------------------------------------------------------------------- what runs on it

# The window manager and the viewer end with the display.
if [ -n "$manager" ]; then
    env -i "${world[@]}" XDG_CONFIG_HOME="$private/config" XDG_CACHE_HOME="$private/cache" "$manager" --sm-disable > "$logs/manager.log" 2>&1 &
    managerPid=$!
    disown "$managerPid"
    tries=0
    until onDisplay xprop -root _NET_SUPPORTING_WM_CHECK 2> /dev/null | grep -q -F 'window id'; do
        [ "$tries" -lt 50 ] || stop 4 "$manager did not start: $(tail -2 "$logs/manager.log" | tr '\n' ' ')"
        sleep 0.1; tries=$((tries + 1))
    done
fi

if [ -n "$watch" ]; then
    env -i HOME="$private/home" PATH="$PATH" LANG="${LANG:-C.UTF-8}" DISPLAY="$DISPLAY" XAUTHORITY="${XAUTHORITY:-${HOME:-}/.Xauthority}" \
        xtigervncviewer -SecurityTypes=None "$private/viewer" > "$logs/viewer.log" 2>&1 &
    viewerPid=$!
    disown "$viewerPid"
    sleep 1
    kill -0 "$viewerPid" 2> /dev/null || stop 4 "the viewer ended at once: $(tail -2 "$logs/viewer.log" | tr '\n' ' ')"
    note "watching display :$number; closing that window ends the watching, not the run"
fi

{
    printf 'display %s\nsize %s\nserver %s\nsession %s\nrecorder %s\n' ":$number" "$size" "$serverPid" "$sessionPid" "$recorderPid"
    [ -z "$managerPid" ] || printf 'manager %s\n' "$managerPid"
    [ -z "$viewerPid" ] || printf 'viewer %s\n' "$viewerPid"
} > "$logs/display.txt"

code=0
env -i "${world[@]}" ${passed[@]+"${passed[@]}"} setpriv --pdeathsig TERM -- "$@" || code=$?

[ ! -s "$logs/refused.log" ] || warn "refused $(wc -l < "$logs/refused.log") request(s) to open something on the desktop, the last: $(tail -1 "$logs/refused.log")"
# The display is asked, not only looked for: a server told to end is still there for a moment after it stops answering.
onDisplay xprop -root _NET_SUPPORTING_WM_CHECK > /dev/null 2>&1 || stop 4 "the display was gone when the command ended, with exit code $code"
[ -z "$managerPid" ] || kill -0 "$managerPid" 2> /dev/null || stop 4 "$manager was gone when the command ended, with exit code $code"
recorded End || stop 4 "the D-Bus session or its recorder was gone when the command ended, with exit code $code"
asked="$(awk 'function count(what) { if (!(what in times)) order[++kinds] = what; times[what]++ }
byName && /^ +string / {
    # A service can be asked for by its name alone, which is a request to the session itself.
    byName = 0; what = $2; gsub(/"/, "", what)
    if (what !~ /^(org\.gnome\.SessionManager|org\.a11y\.Bus|org\.freedesktop\.portal\.Desktop|com\.canonical\.AppMenu\.Registrar)$/) count(what " started by name")
}
/^method call / {
    to = member = ""
    for (i = 1; i <= NF; i++) {
        if ($i ~ /^destination=/) to = substr($i, 13)
        if ($i ~ /^member=/) member = substr($i, 8)
    }
    byName = (to == "org.freedesktop.DBus" && member == "StartServiceByName")
    what = to " " member
    if (to == "org.freedesktop.DBus" || to == "org.a11y.Bus" || to ~ /^:/ || to ~ /^\(null/) next
    if (what == "org.freedesktop.portal.Desktop Get" || what == "com.canonical.AppMenu.Registrar RegisterWindow" || what == "org.gnome.SessionManager IsSessionRunning") next
    count(what)
} END { for (i = 1; i <= kinds; i++) printf "%s%s%s", (i > 1 ? ", " : ""), order[i], (times[order[i]] > 1 ? " (" times[order[i]] ")" : "") }' "$logs/asked.log")"
[ -z "$asked" ] || warn "asked for what this run's D-Bus session does not have: $asked"
exit "$code"
