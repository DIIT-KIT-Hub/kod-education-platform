#!/bin/sh
# Installs the stack on one machine, step by step: checks the machine, asks what only the operator knows, writes .env,
# builds the images, has stack-setup.sh make the keys, writes the two secrets of the operator and starts the stack.
#
#   sh install.sh            asks and installs; run again, it offers the answers of .env and changes only what is answered
#                            otherwise: what the operator wrote into .env by hand stays, and every line that changes is shown
#   sh install.sh check      only checks the machine and changes nothing; exit 1 when the stack cannot run here
#
#   --yes                           asks nothing: the answers are those of .env (an installation by a script, or a repeat)
#   --no-start                      stops before "docker compose up": the keys and .env are there, nothing runs
#   --mail-password-file FILE       the password of the mail server, read from a file instead of the keyboard
#   --telegram-token-file FILE      the token of the Telegram bot, likewise
#
# It does by itself what docs/STACK.md («Запуск») lists by hand, and nothing else: every file it writes is one the guide
# names, so an installation made by hand and one made here are the same. Nothing that exists is made anew (stack-setup.sh
# keeps every key and password); a former .env is kept beside the new one. No secret is printed, put into .env or named on
# a command line: a password goes from the keyboard, without an echo, straight into its file in the state, which only the
# account of the containers reads.
set -eu
umask 077

here="$(cd "$(dirname "$0")" && pwd)"
cd "$here"

mode=install
assume=no
start=yes
mail_password_file=''
telegram_token_file=''

usage() {
    sed -n '2,12p' "$here/install.sh" | sed 's/^# \{0,1\}//'
}

while [ $# -gt 0 ]; do
    case "$1" in
        check) mode=check ;;
        --yes) assume=yes ;;
        --no-start) start=no ;;
        --mail-password-file)
            shift
            mail_password_file="${1:?--mail-password-file needs a file}"
            ;;
        --telegram-token-file)
            shift
            telegram_token_file="${1:?--telegram-token-file needs a file}"
            ;;
        -h | --help)
            usage
            exit 0
            ;;
        *)
            usage >&2
            exit 2
            ;;
    esac
    shift
done

failures=0
warnings=0

say() {
    printf '%s\n' "$*"
}

good() {
    printf '  ok    %s\n' "$*"
}

warn() {
    warnings=$((warnings + 1))
    printf '  WARN  %s\n' "$*"
}

fail() {
    failures=$((failures + 1))
    printf '  FAIL  %s\n' "$*"
}

# at_least HAVE WANT: whether a version "major.minor…" is not older than another.
at_least() {
    printf '%s %s\n' "$1" "$2" | awk '{
        split($1, have, "."); split($2, want, ".")
        if (have[1] + 0 != want[1] + 0) exit !(have[1] + 0 > want[1] + 0)
        exit !(have[2] + 0 >= want[2] + 0)
    }'
}

# current NAME: the value .env gives a setting now, or nothing.
current() {
    if [ -f .env ]; then
        sed -n "s/^$1=//p" .env | tail -n 1
    fi
}

# What docs/STACK.md («Розміри») measured: the small layout ran with some 5 GB for Docker, not with everything at once; the
# reference is written for 16 GB. And the room the images and the first data need.
least_megabytes=4000
small_megabytes=7000
reference_megabytes=15000
disk_megabytes=20000
memory="$(awk '/^MemTotal:/ { print int($2 / 1024) }' /proc/meminfo 2>/dev/null || echo 0)"

# check_machine HOST BIND STATE: what must hold before anything is built. It changes nothing.
check_machine() {
    say "The machine:"
    if [ "$(uname -s)" = Linux ] && [ "$(uname -m)" = x86_64 ]; then
        good "Linux on x86-64"
    else
        fail "the images are built for Linux on x86-64; this is $(uname -s) on $(uname -m)"
    fi

    if ! command -v docker > /dev/null 2>&1; then
        fail "Docker is not installed (Docker Engine 28 or newer with the Compose plugin)"
        return
    fi

    engine="$(docker version --format '{{.Server.Version}}' 2> /dev/null || true)"
    if [ -z "$engine" ]; then
        fail "Docker does not answer this account: start it, or run this as root or as a member of the group docker"
        return
    fi

    if at_least "$engine" 28.0; then
        good "Docker Engine $engine"
    else
        fail "Docker Engine $engine is older than 28"
    fi

    compose="$(docker compose version --short 2> /dev/null || true)"
    if [ -z "$compose" ]; then
        fail "the Compose plugin is missing (docker compose, 2.33 or newer)"
    elif at_least "${compose#v}" 2.33; then
        good "Compose ${compose#v}"
    else
        fail "Compose ${compose#v} is older than 2.33"
    fi

    if [ "$memory" -lt "$least_megabytes" ]; then
        fail "$memory MB of memory for Docker: the smallest layout needs some 5 GB (a machine of 8 GB)"
    elif [ "$memory" -lt "$small_megabytes" ]; then
        warn "$memory MB of memory for Docker: the small layout runs, but not with the malware scan and the logs at once"
    elif [ "$memory" -lt "$reference_megabytes" ]; then
        good "$memory MB of memory: enough for the small layout (compose.small.yaml)"
    else
        good "$memory MB of memory"
    fi

    root="$(docker info --format '{{.DockerRootDir}}' 2> /dev/null || true)"
    free="$(df -Pm "${root:-/var/lib/docker}" 2> /dev/null | awk 'NR == 2 { print $4 }')"
    if [ -n "$free" ] && [ "$free" -lt "$disk_megabytes" ]; then
        warn "$free MB free where Docker keeps its data: the images and the first data need some $disk_megabytes MB"
    elif [ -n "$free" ]; then
        good "$free MB free where Docker keeps its data"
    fi

    case "$3" in
        /mnt/[a-z]/* | /mnt/[a-z])
            fail "the state folder $3 is on a Windows drive: every file there shows the mode 0777, and the cabinet refuses a key others may read. Name a folder of WSL's own file system"
            ;;
        *) good "the state folder is $3" ;;
    esac

    case "$here" in
        /mnt/[a-z]/*) warn "the repository lies on a Windows drive: building from there is slow; a copy in WSL's own file system is better" ;;
    esac

    if [ -n "$(docker compose ps --quiet proxy 2> /dev/null || true)" ]; then
        good "the stack is running here already: its port is its own"
    elif command -v ss > /dev/null 2>&1; then
        if [ -n "$(ss -Hltn 'sport = :443' 2> /dev/null)" ]; then
            fail "port 443 is taken by another program: the site listens there"
        else
            good "port 443 is free"
        fi
    fi

    if command -v timedatectl > /dev/null 2>&1 && [ "$(timedatectl show -p NTPSynchronized --value 2> /dev/null)" = no ]; then
        warn "the clock is not synchronized: the codes of an authenticator and the time of a signature depend on it"
    fi

    if ! command -v iptables > /dev/null 2>&1; then
        warn "iptables is missing: stack-egress.sh cannot limit where the containers connect"
    elif [ "$(id -u)" != 0 ]; then
        warn "not root: the rules of stack-egress.sh are yours to apply afterwards (sudo sh stack-egress.sh apply)"
    fi

    if [ "$2" != 127.0.0.1 ] && command -v getent > /dev/null 2>&1 && [ -z "$(getent hosts "$1" 2> /dev/null)" ]; then
        warn "the name $1 leads nowhere yet: browsers find the site once the DNS names this machine"
    fi
}

# closed: the input ended where an answer was awaited. Without this the first question was asked for ever (review R17-05).
closed() {
    printf '\n' >&2
    echo "The input ended before every question was answered. Answer at a terminal, or run with --yes to take the answers of .env." >&2
    exit 2
}

# ask QUESTION DEFAULT: an answer from the keyboard; an empty one, or --yes, is the default.
ask() {
    if [ "$assume" = yes ]; then
        answer="$2"
        return
    fi

    if [ -n "$2" ]; then
        printf '%s [%s]: ' "$1" "$2" >&2
    else
        printf '%s: ' "$1" >&2
    fi

    # A last line without its line break is still an answer; no line at all is nobody answering.
    if ! IFS= read -r answer && [ -z "$answer" ]; then
        closed
    fi

    if [ -z "$answer" ]; then
        answer="$2"
    fi
}

# ask_yes QUESTION DEFAULT: "yes" or "no".
ask_yes() {
    while :; do
        ask "$1 (yes/no)" "$2"
        case "$answer" in
            y | Y | yes | Yes | YES)
                answer=yes
                return
                ;;
            n | N | no | No | NO)
                answer=no
                return
                ;;
        esac
        say "  Answer yes or no." >&2
    done
}

# ask_secret QUESTION FILE: a secret from a file, else from the keyboard without an echo; nothing with --yes.
ask_secret() {
    secret=''
    if [ -n "$2" ]; then
        secret="$(tr -d '\r\n' < "$2")"
        return
    fi

    if [ "$assume" = yes ]; then
        return
    fi

    printf '%s (not shown; empty keeps what is there): ' "$1" >&2
    if [ -t 0 ]; then
        terminal="$(stty -g)"
        trap 'stty "$terminal"' EXIT
        trap 'exit 130' INT TERM
        stty -echo
        if ! IFS= read -r secret && [ -z "$secret" ]; then
            closed
        fi

        stty "$terminal"
        trap - EXIT INT TERM
        printf '\n' >&2
    elif ! IFS= read -r secret && [ -z "$secret" ]; then
        closed
    fi
}

# plain VALUE: whether a value can stand in .env as it is (no space, quote, "#", "$" or backslash).
plain() {
    case "$1" in
        *[!A-Za-z0-9@%+=:,./_-]*) return 1 ;;
    esac
}

# in_list ITEM LIST SEPARATOR: whether a list names an item.
in_list() {
    case "$3$2$3" in
        *"$3$1$3"*) return 0 ;;
    esac
    return 1
}

if [ "$mode" = check ]; then
    host="$(current ODC_HOST)"
    bind="$(current ODC_BIND)"
    state="$(current ODC_STATE)"
    check_machine "${host:-cabinet.example.org}" "${bind:-127.0.0.1}" "${state:-$here/state}"
    say ""
    say "$failures problems, $warnings warnings."
    [ "$failures" -eq 0 ] || exit 1
    exit 0
fi

if [ ! -f env.example ] || [ ! -f compose.yaml ] || [ ! -f stack-setup.sh ]; then
    echo "Run this in deploy/stack of the repository: env.example, compose.yaml and stack-setup.sh belong beside it." >&2
    exit 2
fi

if [ "$assume" = yes ] && [ ! -f .env ]; then
    echo "--yes takes its answers from .env, which is not there: copy env.example to .env and fill it in, or run without --yes." >&2
    exit 2
fi

say "The cabinet's stack on this machine (docs/STACK.md). An empty answer keeps what stands in the brackets."
say ""

# What .env chose before, as the defaults of a repeat.
files="$(current COMPOSE_FILE)"
profiles="$(current COMPOSE_PROFILES)"
# was NAME DEFAULT: whether the former .env took a file of Compose; the default where there was no .env.
was() {
    if [ -z "$files" ]; then
        echo "$2"
    elif in_list "compose.$1.yaml" "$files" :; then
        echo yes
    else
        echo no
    fi
}

former_host="$(current ODC_HOST)"
while :; do
    ask "The name of the site, as people will type it (lower case, no port)" "$former_host"
    host="$answer"
    case "$host" in
        '' | .* | -* | *[!a-z0-9.-]* | cabinet.example.org) say "  A host name in lower case, such as cabinet.your-organization.ua." >&2 ;;
        # The cabinet itself refuses to start as such a site: the links of its e-mails would lead nowhere.
        localhost | *.localhost | *[0-9] | *.)
            say "  Not the local machine and not an address: a name, such as cabinet.your-organization.ua. For a trial on this" >&2
            say "  machine alone, any name you add to its hosts file (cabinet.test)." >&2
            ;;
        *.*) break ;;
        *) say "  A full name with a dot, such as cabinet.your-organization.ua." >&2 ;;
    esac
    [ "$assume" = no ] || exit 2
done

while :; do
    ask "The e-mail address of the first administrator (the activation code goes there)" "$(current ODC_ADMIN_EMAIL)"
    admin="$answer"
    case "$admin" in
        admin@example.org | *@*@* | '' | *.local) say "  A real address such as name@your-organization.ua: the activation code goes there." >&2 ;;
        ?*@?*.?*) if plain "$admin"; then break; fi ;;
        *) say "  An address such as name@your-organization.ua." >&2 ;;
    esac
    [ "$assume" = no ] || exit 2
done

bind="$(current ODC_BIND)"
keep_bind=no
case "${bind:-127.0.0.1}" in
    127.0.0.1 | 0.0.0.0) ;;
    *)
        # An address of the operator's own choice, one interface of the machine: a repeat must not move the site away from
        # it without a word (review R17-01).
        if ! plain "$bind"; then
            echo "ODC_BIND of .env is no address: $bind" >&2
            exit 2
        fi

        ask_yes "The site listens on $bind, as .env says. Keep that address" yes
        keep_bind="$answer"
        ;;
esac
if [ "$keep_bind" = no ]; then
    if [ "${bind:-127.0.0.1}" = 0.0.0.0 ]; then everybody=yes; else everybody=no; fi
    ask_yes "Open the site to other machines (no: this machine alone, for a trial)" "$everybody"
    if [ "$answer" = yes ]; then bind=0.0.0.0; else bind=127.0.0.1; fi
fi

state="$(current ODC_STATE)"
ask "The folder of the keys and passwords (keep a copy of it apart from the backups)" "${state:-$here/state}"
state="$answer"
case "$state" in
    /*) ;;
    *) state="$here/$state" ;;
esac
if ! plain "$state"; then
    echo "The folder of the state must have a plain path: letters, digits, and . _ - / only." >&2
    exit 2
fi

# The memory decides only where nothing was chosen yet: a repeat keeps the layout .env names (review R17-01).
if [ "$memory" -lt "$reference_megabytes" ]; then by_memory=yes; else by_memory=no; fi
ask_yes "Use the small layout for a machine of 8 GB (no: the reference for 16 GB)" "$(was small "$by_memory")"
small="$answer"
ask_yes "Scan uploaded files for malware (ClamAV; the first download of its data takes ten minutes)" "$(was scan yes)"
scan="$answer"
ask_yes "Keep the logs of every container searchable here (OpenSearch; some 1.5 GB of memory)" "$(was logs no)"
logs="$answer"
dashboards=no
if [ "$logs" = yes ]; then
    if in_list dashboards "$profiles" ,; then dashboards_default=yes; else dashboards_default=no; fi
    ask_yes "With the page to read the logs (OpenSearch Dashboards)" "$dashboards_default"
    dashboards="$answer"
fi

recognition="$(current ODC_RECOGNITION)"
if [ "$recognition" = true ]; then recognition=yes; else recognition=no; fi
ask_yes "Recognize the text of scanned documents for the search (seconds of a processor a page)" "$recognition"
if [ "$answer" = yes ]; then recognition=true; else recognition=false; fi

say ""
say "E-mail: the cabinet sends activation codes and notices through your mail server."
ask "The mail server (empty: none yet)" "$(current ODC_SMTP_HOST)"
smtp_host="$answer"
smtp_port="$(current ODC_SMTP_PORT)"
smtp_user="$(current ODC_SMTP_USER)"
mail_from="$(current ODC_MAIL_FROM)"
mail_folder="$(current ODC_MAIL_FOLDER)"
mail_password=''
if [ -n "$smtp_host" ]; then
    ask "Its port" "${smtp_port:-587}"
    smtp_port="$answer"
    ask "The account at the mail server" "$smtp_user"
    smtp_user="$answer"
    ask "The address the e-mails come from" "${mail_from:-$smtp_user}"
    mail_from="$answer"
    ask_secret "The password of that account" "$mail_password_file"
    mail_password="$secret"
    mail_folder=''
else
    say "  Without a mail server nobody can activate an account. For a trial the e-mails, the codes among them, can stay"
    say "  as files in the cabinet's data. Never on a server people use."
    if [ -n "$mail_folder" ]; then folder_default=yes; else folder_default=no; fi
    ask_yes "Keep the e-mails as files (a trial only)" "$folder_default"
    if [ "$answer" = yes ]; then mail_folder=/var/lib/odc/mail; else mail_folder=''; fi
fi

say ""
ask_yes "Send notifications to Telegram (a bot of your own from @BotFather)" "$(was gateway no)"
telegram="$answer"
bot="$(current ODC_TELEGRAM_BOT)"
bot_id="$(current ODC_TELEGRAM_BOT_ID)"
token=''
if [ "$telegram" = yes ]; then
    # What the cabinet and the gateway would refuse at their start is refused here, before anything is written (review
    # R17-05): the rules are those of Notifications:Telegram:BotName and of TelegramToken.
    while :; do
        ask "The user name of the bot, without @" "$bot"
        bot="${answer#@}"
        case "$bot" in
            *[!A-Za-z0-9_]*) bot_is=odd ;;
            ?????*) if [ "${#bot}" -le 32 ]; then bot_is=fine; else bot_is=odd; fi ;;
            *) bot_is=odd ;;
        esac
        [ "$bot_is" = odd ] || break
        say "  The user name @BotFather gave the bot: 5 to 32 Latin letters, digits and _ (such as my_cabinet_bot)." >&2
        [ "$assume" = no ] || exit 2
    done

    ask_secret "The token of the bot" "$telegram_token_file"
    token="$secret"
    if [ -n "$token" ]; then
        number="${token%%:*}"
        key="${token#*:}"
        case "$token" in
            *[!0-9A-Za-z_:-]* | *:*:* | :* | *: | [!0-9]*) token_is=odd ;;
            [0-9]*:?*) token_is=fine ;;
            *) token_is=odd ;;
        esac
        case "$number" in
            *[!0-9]*) token_is=odd ;;
        esac
        if [ "${#number}" -gt 18 ] || [ "${#key}" -lt 20 ] || [ "${#key}" -gt 128 ]; then
            token_is=odd
        fi

        key=''
        if [ "$token_is" = odd ]; then
            echo "That is no token of @BotFather (a number, a colon and a key of 20 signs or more). Nothing was written." >&2
            exit 2
        fi

        bot_id="$number"
    fi

    if [ -z "$bot" ] || [ -z "$bot_id" ]; then
        echo "Telegram needs the name of the bot and, the first time, its token." >&2
        exit 2
    fi
else
    bot=''
    bot_id=''
fi

push="$(current ODC_PUSH_CONTACT)"
ask "The contact push services may write to, mailto:… or an https page (empty: no push messages)" "$push"
push="$answer"

for value in "$smtp_host" "$smtp_port" "$smtp_user" "$mail_from" "$bot" "$push"; do
    if ! plain "$value"; then
        echo "An answer holds a space or a sign .env cannot keep as it is: $value" >&2
        exit 2
    fi
done

former_files="$files"
former_profiles="$profiles"
files=compose.yaml
profiles=''
add() {
    files="$files:compose.$1.yaml"
    profiles="${profiles:+$profiles,}${2:-$1}"
}
[ "$scan" = no ] || add scan
[ "$telegram" = no ] || add gateway
[ "$logs" = no ] || add logs
[ "$dashboards" = no ] || profiles="$profiles,dashboards"
# Always the last one: it lowers the limits the other files set.
[ "$small" = no ] || files="$files:compose.small.yaml"

# What .env named beside the stack's own files and profiles is the operator's (a file of the site's own, the companions
# of a trial) and stays where it stood (review R17-01): of the former lists only the stack's own parts that are no longer
# chosen go, and a part chosen anew takes its place among the stack's, the small layout after the others.
merged() {
    printf '%s\n%s\n%s\n' "$1" "$2" "$3" | awk -v separator="$4" '
        NR == 1 { former_count = split($0, former, separator); next }
        NR == 2 { chosen_count = split($0, chosen, separator); next }
        {
            own_count = split($0, names, " ")
            for (i = 1; i <= own_count; i++) own[names[i]] = 1
            for (i = 1; i <= chosen_count; i++) wanted[chosen[i]] = 1
            count = 0
            if (chosen_count > 0 && chosen[1] == "compose.yaml") { out[++count] = chosen[1]; seen[chosen[1]] = 1 }
            for (i = 1; i <= former_count; i++) {
                name = former[i]
                if (name == "" || (name in seen) || ((name in own) && !(name in wanted))) continue
                out[++count] = name
                seen[name] = 1
            }
            for (i = 1; i <= chosen_count; i++) {
                name = chosen[i]
                if (name == "" || (name in seen)) continue
                at = 0
                for (j = 1; j <= count; j++) {
                    if ((out[j] in own) && (name == "compose.small.yaml" || out[j] != "compose.small.yaml")) at = j
                }
                for (j = count; j > at; j--) out[j + 1] = out[j]
                out[at + 1] = name
                count++
                seen[name] = 1
            }
            line = ""
            for (i = 1; i <= count; i++) line = line (i > 1 ? separator : "") out[i]
            print line
        }'
}

files="$(merged "$former_files" "$files" 'compose.yaml compose.scan.yaml compose.gateway.yaml compose.logs.yaml compose.small.yaml' :)"
profiles="$(merged "$former_profiles" "$profiles" 'scan gateway logs dashboards' ,)"
if ! plain "$files" || ! plain "$profiles"; then
    echo "COMPOSE_FILE or COMPOSE_PROFILES of .env holds a space or a sign .env cannot keep as it is." >&2
    exit 2
fi

say ""
check_machine "$host" "$bind" "$state"
if [ "$failures" -gt 0 ]; then
    say ""
    say "The stack cannot run here until the lines marked FAIL are put right. Nothing was written."
    exit 1
fi

if [ "$warnings" -gt 0 ]; then
    ask_yes "Go on with these warnings" yes
    [ "$answer" = yes ] || exit 1
fi

# The new .env is env.example with the answers in place, so every comment of the sample stays beside its setting. A
# setting the sample only mentions in a comment (the networks, the ways out) keeps the line the former .env had.
value_of() {
    case "$1" in
        COMPOSE_FILE) echo "$files" ;;
        COMPOSE_PROFILES) echo "$profiles" ;;
        ODC_HOST) echo "$host" ;;
        ODC_ADMIN_EMAIL) echo "$admin" ;;
        ODC_BIND) echo "$bind" ;;
        ODC_SMTP_HOST) echo "$smtp_host" ;;
        ODC_SMTP_PORT) echo "${smtp_port:-587}" ;;
        ODC_SMTP_USER) echo "$smtp_user" ;;
        ODC_MAIL_FROM) echo "$mail_from" ;;
        ODC_MAIL_FOLDER) echo "$mail_folder" ;;
        ODC_TELEGRAM_BOT) echo "$bot" ;;
        ODC_TELEGRAM_BOT_ID) echo "$bot_id" ;;
        ODC_RECOGNITION) echo "$recognition" ;;
        ODC_PUSH_CONTACT) echo "$push" ;;
        ODC_STATE) echo "$state" ;;
        *) return 1 ;;
    esac
}

new=".env.new.$$"
trap 'rm -f "$new"' EXIT
while IFS= read -r line || [ -n "$line" ]; do
    name=''
    case "$line" in
        '# '[A-Z]*=*)
            name="${line#\# }"
            name="${name%%=*}"
            ;;
        [A-Z]*=*) name="${line%%=*}" ;;
    esac

    case "$name" in
        '' | *[!A-Z_]*) printf '%s\n' "$line" ;;
        COMPOSE_PATH_SEPARATOR) printf '%s\n' "$line" ;;
        *)
            if value="$(value_of "$name")"; then
                printf '%s=%s\n' "$name" "$value"
            elif [ -f .env ] && grep -q "^$name=" .env; then
                grep "^$name=" .env | tail -n 1
            else
                printf '%s\n' "$line"
            fi
            ;;
    esac
done < env.example > "$new"

# What the operator wrote into .env that the sample does not name (the images of a registry of their own, which
# compose.yaml reads) is theirs: it goes over as it stands, with the comment above it (review R17-01).
own_header='# Settings of this machine the sample does not name, kept as they were.'
if [ -f .env ]; then
    own="$(awk -v header="$own_header" '
        FNR == NR {
            sample[$0] = 1
            line = $0
            sub(/^# /, "", line)
            if (match(line, /^[A-Za-z_][A-Za-z0-9_]*=/)) known[substr(line, 1, RLENGTH - 1)] = 1
            next
        }
        /^#/ {
            if ($0 == header || ($0 in sample)) comments = ""; else comments = comments $0 "\n"
            next
        }
        /^[A-Za-z_][A-Za-z0-9_]*=/ {
            name = substr($0, 1, index($0, "=") - 1)
            if (!(name in known)) printf "%s%s\n", comments, $0
            comments = ""
            next
        }
        { comments = "" }' env.example .env)"
    if [ -n "$own" ]; then
        printf '\n%s\n%s\n' "$own_header" "$own" >> "$new"
    fi
fi

if [ -f .env ]; then
    if cmp -s .env "$new"; then
        say "The answers are those .env holds already."
    else
        # Every line that changes is shown before it is written: .env holds no secret.
        say ""
        say "What changes in .env (- as it was, + as it will be):"
        if command -v diff > /dev/null 2>&1; then
            diff .env "$new" | sed -n -e 's/^< /  - /p' -e 's/^> /  + /p' || true
        else
            say "  (diff is not installed: compare the former file with the new one)"
        fi

        ask_yes "Write these changes" yes
        if [ "$answer" = no ]; then
            say "Nothing was written."
            exit 1
        fi

        kept=".env.before-$(date +%Y%m%d-%H%M%S)"
        cp -p .env "$kept"
        say "The former .env is kept as $kept."
    fi
fi

mv "$new" .env
trap - EXIT
chmod 0600 .env
mkdir -p "$state"

say ""
say "Building the images (the first time this takes a while)..."
docker compose build --quiet < /dev/null
say "Making the keys and the passwords in $state (what is there stays as it is)..."
docker compose run --rm setup < /dev/null

# write_secret PATH VALUE: a value of the operator's, into its file of the state, for the account of the containers alone.
# The value goes through the standard input: no command line and no variable of a container ever holds it.
write_secret() {
    printf '%s' "$2" | docker compose run --rm -T --entrypoint /bin/sh setup -c '
        set -eu
        umask 077
        file="/state/$1"
        cat > "$file.new"
        chmod 0400 "$file.new"
        chown 1654:1654 "$file.new"
        mv "$file.new" "$file"' sh "$1"
}

if [ -n "$mail_password" ]; then
    write_secret secrets/worker/Email__Password "$mail_password"
    say "The password of the mail server is written."
fi

if [ -n "$token" ]; then
    write_secret secrets/gateway/telegram_token "$token"
    say "The token of the bot is written."
fi

mail_password=''
token=''
secret=''

if [ "$start" = no ]; then
    say ""
    say "Nothing is started (--no-start). To start: docker compose up --detach --wait"
    exit 0
fi

say "Starting the stack and waiting until every container is healthy..."
docker compose up --detach --wait < /dev/null

rules=applied
if [ "$(id -u)" = 0 ] && command -v iptables > /dev/null 2>&1; then
    sh stack-egress.sh apply
else
    rules=missing
fi

say ""
say "The cabinet runs at https://$host."
say ""
say "What is left for you:"
if [ "$rules" = missing ]; then
    say "  - As root: sh $here/stack-egress.sh apply — until then the containers may connect anywhere. To have the rules"
    say "    after every start of the machine, install odc-stack-egress.service beside it."
else
    say "  - The rules of the containers' ways out are in force. They do not survive a restart of the machine: install"
    say "    odc-stack-egress.service beside this file."
fi
say "  - The site has a certificate of the stack's own authority. Put your real one into $state/tls/site.crt and"
say "    site.key (then: docker compose restart proxy), or trust $state/ca/site-ca.crt in the browsers of a trial."
if [ -n "$former_host" ] && [ "$former_host" != "$host" ]; then
    say "    The site was called $former_host before, and its certificate still names that: delete $state/tls/site.crt"
    say "    and site.key and run this again to have one made for $host."
fi
if [ -n "$mail_folder" ]; then
    say "  - Activate $admin at https://$host/account/activate. The e-mail with the code is a file:"
    say "    docker compose exec worker ls /var/lib/odc/mail"
elif [ -n "$smtp_host" ]; then
    say "  - Activate $admin at https://$host/account/activate with the code that is e-mailed."
else
    say "  - No mail server is named: nobody can activate an account until one is (run this again)."
fi
say "  - Keep a copy of $state apart from the backups: without it neither a database nor a backup opens."
say "  - Scheduled backups are off until you turn them on (docs/ORGANIZATION-DATABASES.md, «Копії за розкладом»)."
