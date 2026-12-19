#!/usr/bin/env bash
# Self-test: (re)start FFV with [AutoTest] Run = NewGame, wait for the mod's "[AUTOTEST] RESULT" line,
# print a summary, make sure the game is closed. Usage: tools/autotest.sh [timeout_seconds] [extra grep tags]
#   e.g. tools/autotest.sh 180 'WORLD|MUSIC'
# STARTMAP=1 tools/autotest.sh ...  start on that map id instead (test only; StartMap = WorldMap).
# STARTPOINT=1  with STARTMAP: start on that entry point (the map's object_id) instead of the default.
# BATTLE=<monster_party id> tools/autotest.sh ...  after the map loads, start that battle (test only).
# ENEMYHP=<percent> REFILL=true  with BATTLE: start enemies at that HP %, keep the party alive (test only).
# PATH_KEYS=Up:2,Left:0.5  after loading, hold these directions (seconds each), report the map the party ends on.
#              Any key by name (Action, Cancel, Menu...): a hold of that long; Wait:s presses nothing for s seconds.
#              Taps in menus and shops: Action:0.1,Wait:1 (a long hold repeats: Action:2 bought four bottles).
# WALK=true  walk the map until a random battle starts, then watch it (test only).
# MAP=true   open the full-screen world map after loading (result + SHOT there).
# SKIPAT=<s>  press Skip that many seconds into FFI's opening (default 0.5: skip it; SKIPAT=0 watches it all, for testing the opening).
# OPFROM=<n>  jump the opening script to instruction n right after it starts (test the later scenes).
# MAINMENU=true  open the main menu after loading, log the music, close it (menu music test).
# MMKEYS=Down,Confirm  with MAINMENU=true: press these keys in the main menu and give the result there (menu open).
#   A command name (Magic, Job, Ability ...) opens it directly; Wait skips a beat (0.8 s) for a window to open.
#   Down1, Right1 ...: exactly one step (a plain Down can skip several rows of a long list).
# MILESTONES=Earth,Bahamut  set FFI progression milestones after loading (JobSystem; Fire, Water, Wind too).
# JOBLV=7:3,6:2  give every FFI character that many learned abilities in those jobs after loading.
# MAGIC=all|new  give the party every spell (FFV and the new FFI ones) or only the new ones after loading.
# ITEMS=all  put three of every FFI weapon, armor piece and item in the bag after loading; ITEMS=menu also uses
#   X-Potion, Dry Ether and Sleeping Bag through the menu's functions on the first member at 1 HP / 1 MP.
# RUNSCRIPT=sc_npc_20020_6  run this script of the start map 4 s after it loads (FfiMaps; FFI's script names).
# RUNAT=25:15[:349]  put the party on that cell (Tiled's tile x:y; z the level: 349 inside on Bottom, 149 Upper)
#              2 s after the start map loads (before RUNSCRIPT starts).
# RUNDELAY=12  with RUNSCRIPT: start it this many seconds after the start map loads (default 4), e.g. after a PATH_KEYS walk.
# TRACE=false  with RUNSCRIPT: no instruction trace. The trace's Harmony trampolines swallow an exception the game
#              would throw (it ends the script there), so check a finished scene untraced too.
# SAVECHECK=true  a save round trip with every disk and Steam Cloud write blocked (SaveCheck.cs): the game's own
#           Save runs, the save it would write is checked and loaded back. Without it, tests never save.
#           SAVEKEEP=<file> also writes that save (JSON) outside the game's save folder; a later run with
#           SAVECHECK=true SAVELOAD=<file> loads it at the title of a fresh boot instead of New Game.
#           SAVECHECK=true SAVELOAD=slot loads the newest save on disk as it is (the player's own; writes stay blocked).
#           SAVECHECK=true SAVELOAD=auto loads the autosave (read only).
# TITLECONFIG=true  open the title's Options config window instead of New Game (and stay there)
# GAMESWITCH=FFV  [Game] Current for this run only (the live value comes back after it)
# STALL=90  end the run (with a screenshot under SHOT=1) when the game log has been silent this long: a stalled
#           or idle game state. 0 = off; raise it for a test that is legitimately quiet (a long Wait).
# LEADER=3  press R1 (SwitchRight) that many times 1 s after the start map loads: another member leads.
# BGMTOUR=1073,1074,1070  play those tracks in turn on the start map, 4 s each, through FFV's loader (issue #8);
#           BGMKEEP=false leaves the tracks FFV drops dropped.
# SCENESKIP=true  press Skip 1.5 s into every FFI story scene (the scene skip, issue #9).
# RUNPRESS=60  with RUNSCRIPT: press Action every 0.8 s for that long after it starts (messages, its battle;
#   STRONG / CAST apply to a script's battle too).
# VEHICLE=1004:203:146  put that vehicle on the world map at tile (x, y) once the start map loads (FfiVehicles).
# GIL=50000  the party's gil after the map loads (shops).
# GIVE=6059,6052  put these contents (our ids; key items too) in the bag after the map loads; add ,optimal to then
#           run the equip menu's Optimal for everyone and log the equipment before and after.
# FLAGS=S1:7,S4:143,T2:244  set FFI flags (FFI's category and index, FfiFlags) when the field first loads (before the
#              start map's entry script, which picks entity sets by flags) and again after the map loads. On the world map
#              use STARTPOINT=2 too: the skipped opening ends by setting ev_e_0005 (the unbuilt bridge) over them.
# FIRSTJOB=5  switch the first party member to that job after loading (menus open on the first member).
# STRONG=1  with BATTLE: the party is level 50, 9999 HP, high defense for the battle (adds STRONG to CAST).
#   CAST tokens: WEAK (enemies start at 1 HP, no defense or evasion), STRONG, ST<n> (allies start with condition n, e.g. ST9,ST6 = blind, mute; ST11/1 = only the
#   first ally; an injected Petrify cannot be cured, use a Cockatrice), EST<n> (enemies start with condition n, e.g. EST24 = Shell), L<n>, HURT.
# CAST=7101,7108  with BATTLE: the party casts these ability ids instead of Fight, one per act; [CAST] state lines show the effects.
#                 I<content> uses that item from the bag instead (e.g. I6004 = X-Potion; ITEMS=all fills the bag).
#                 L40 in the list sets the casters' level for that battle (status spells hit by level).
#                 HURT in the list: ally targets drop to 1 HP before each ally-targeted cast (heal tests).
# WATCH=70   with BATTLE: seconds to watch the battle (default 25).
# BATTLEKEYS=Wait,Wait,Down,Confirm  with BATTLE: keys pressed 0.7 s apart instead of Confirm now and then.
# MENU=<n>   stop on the party screen after n scripted keys (0 main, 1 error popup, 3 names, 4 start popup).
# MENUKEYS=Down,Confirm  press these party-screen keys instead and stop where they lead (end with ,Go to carry on into the game).
# SHOT=1 tools/autotest.sh ...  also saves a half-size screenshot at the result to $SHOTDIR/autotest.png
#   (SHOTDELAY=<s>: that many seconds after the result, e.g. at the end of a RUNSCRIPT test).
# SHOTEVERY=2  the game itself saves a full-size screenshot every 2 s to $SHOTDIR/every/sNNN.png (scenes, walks).
# Config is restored to Run = Off afterwards, so a normal launch is never automated by accident.
set -u
cd "$(dirname "$0")/.."
GAME="$HOME/.steam/root/steamapps/common/FINAL FANTASY V PR"
LOG="$GAME/BepInEx/LogOutput.log"
LIMIT="${1:-180}"
TAGS="${2:-}"
P='FINAL FANTASY V.ex[e]'

pkill -f "$P"; timeout 5 tail -f /dev/null
python3 tools/setcfg.py AutoTest Run NewGame >/dev/null
python3 tools/setcfg.py AutoTest StartMap "${STARTMAP:-0}" >/dev/null
python3 tools/setcfg.py AutoTest StartPoint "${STARTPOINT:-0}" >/dev/null
python3 tools/setcfg.py AutoTest Battle "${BATTLE:-0}" >/dev/null
python3 tools/setcfg.py AutoTest EnemyHpPercent "${ENEMYHP:-0}" >/dev/null
python3 tools/setcfg.py AutoTest PartyRefill "${REFILL:-false}" >/dev/null
python3 tools/setcfg.py AutoTest Walk "${WALK:-false}" >/dev/null
python3 tools/setcfg.py AutoTest Path "${PATH_KEYS:-}" >/dev/null
python3 tools/setcfg.py AutoTest OpenMap "${MAP:-false}" >/dev/null
python3 tools/setcfg.py AutoTest OpenMenu "${MAINMENU:-false}" >/dev/null
python3 tools/setcfg.py AutoTest SkipOpeningAt "${SKIPAT:-0.5}" >/dev/null
python3 tools/setcfg.py AutoTest OpeningFrom "${OPFROM:-0}" >/dev/null
python3 tools/setcfg.py AutoTest ShotEvery "${SHOTEVERY:-0}" >/dev/null
python3 tools/setcfg.py AutoTest ShotDir "${SHOTEVERY:+${SHOTDIR:-/tmp/claude-1000/s/361572701470/scratchpad}/every}" >/dev/null
python3 tools/setcfg.py AutoTest MenuShot "${MENU:--1}" >/dev/null
python3 tools/setcfg.py AutoTest MenuKeys "${MENUKEYS:-}" >/dev/null
python3 tools/setcfg.py AutoTest MainMenuKeys "${MMKEYS:-}" >/dev/null
python3 tools/setcfg.py AutoTest Milestones "${MILESTONES:-}" >/dev/null
python3 tools/setcfg.py AutoTest JobLevels "${JOBLV:-}" >/dev/null
python3 tools/setcfg.py AutoTest Magic "${MAGIC:-}" >/dev/null
python3 tools/setcfg.py AutoTest Items "${ITEMS:-}" >/dev/null
python3 tools/setcfg.py AutoTest FirstJob "${FIRSTJOB:-0}" >/dev/null
python3 tools/setcfg.py AutoTest RunScript "${RUNSCRIPT:-}" >/dev/null
python3 tools/setcfg.py AutoTest Vehicle "${VEHICLE:-}" >/dev/null
python3 tools/setcfg.py AutoTest RunPress "${RUNPRESS:-0}" >/dev/null
python3 tools/setcfg.py AutoTest RunAt "${RUNAT:-}" >/dev/null
python3 tools/setcfg.py AutoTest RunDelay "${RUNDELAY:-4}" >/dev/null
python3 tools/setcfg.py AutoTest Leader "${LEADER:-0}" >/dev/null
python3 tools/setcfg.py AutoTest SceneSkip "${SCENESKIP:-false}" >/dev/null
python3 tools/setcfg.py AutoTest BgmTour "${BGMTOUR:-}" >/dev/null
python3 tools/setcfg.py AutoTest BgmKeep "${BGMKEEP:-true}" >/dev/null
python3 tools/setcfg.py AutoTest Trace "${TRACE:-true}" >/dev/null
python3 tools/setcfg.py AutoTest Flags "${FLAGS:-}" >/dev/null
python3 tools/setcfg.py AutoTest Gil "${GIL:-0}" >/dev/null
python3 tools/setcfg.py AutoTest Give "${GIVE:-}" >/dev/null
python3 tools/setcfg.py AutoTest SaveCheck "${SAVECHECK:-false}" >/dev/null
python3 tools/setcfg.py AutoTest SaveKeep "${SAVEKEEP:-}" >/dev/null
python3 tools/setcfg.py AutoTest SaveLoad "${SAVELOAD:-}" >/dev/null
python3 tools/setcfg.py AutoTest TitleConfig "${TITLECONFIG:-false}" >/dev/null
CFG="$HOME/.steam/root/steamapps/common/FINAL FANTASY V PR/BepInEx/config/com.typingcat.ffv.ff1mod.cfg"
GAMEWAS=$(awk '/^\[Game\]/{g=1;next} /^\[/{g=0} g && /^Current *=/{sub(/^Current *= */,"");print;exit}' "$CFG")
# the player's own Game switch (GAMESWITCH, or the Options row in a TITLECONFIG run) is put back on exit, even
# when the run is cut short
WALKWAS=$(awk '/^WalkSpeed *=/{sub(/^WalkSpeed *= */,"");print;exit}' "$CFG")   # and the Walking Speed row (MMKEYS can change it)
trap 'python3 tools/setcfg.py Game Current "${GAMEWAS:-FFI}" >/dev/null; python3 tools/setcfg.py Field WalkSpeed "${WALKWAS:-Original}" >/dev/null' EXIT
[ -n "${GAMESWITCH:-}" ] && python3 tools/setcfg.py Game Current "$GAMESWITCH" >/dev/null
CASTV="${CAST:-}"; [ -n "${STRONG:-}" ] && CASTV="STRONG${CASTV:+,$CASTV}"
python3 tools/setcfg.py AutoTest Cast "$CASTV" >/dev/null
python3 tools/setcfg.py AutoTest BattleWatchSeconds "${WATCH:-25}" >/dev/null
python3 tools/setcfg.py AutoTest BattleKeys "${BATTLEKEYS:-}" >/dev/null
LOGWAS=$(stat -c %Y "$LOG" 2>/dev/null || echo 0)
steam steam://rungameid/1173810 >/dev/null 2>&1 & disown
# the old log is only replaced once the game starts writing: wait for that (90 s), or a stale log's RESULT line
# would pass for this run's (it did, 2026-12-14, while Steam ignored the launch)
for i in $(seq 1 45); do
  [ "$(stat -c %Y "$LOG" 2>/dev/null || echo 0)" != "$LOGWAS" ] && break
  timeout 2 tail -f /dev/null
done
if [ "$(stat -c %Y "$LOG" 2>/dev/null || echo 0)" = "$LOGWAS" ]; then
  echo "LAUNCH FAILED: the game did not start (no new log in 90 s; is Steam showing a dialog?)"
  python3 tools/setcfg.py AutoTest Run Off >/dev/null
  exit 3
fi
timeout 5 tail -f /dev/null
start=$(date +%s)
result=""
# watchdog: the log silent for STALL s (default 90; 0 = off) means a stalled or idle game (a map that never
# loads, a script waiting on nothing): report it, screenshot it, end the run instead of sitting out the limit
STALL=${STALL:-90}
stalled() {
  [ "$STALL" = 0 ] && return 1
  local age=$(( $(date +%s) - $(stat -c %Y "$LOG" 2>/dev/null || date +%s) ))
  [ "$age" -lt "$STALL" ] && return 1
  echo "STALL: no log activity for ${age} s ($(( $(date +%s) - start )) s into the run); last lines:"
  grep -v "^\s*$" "$LOG" | tail -4 | cut -c1-200 | sed 's/^/  /'
  return 0
}
while [ $(( $(date +%s) - start )) -lt "$LIMIT" ]; do
  result=$(grep -m1 "\[AUTOTEST\] RESULT" "$LOG" 2>/dev/null)
  [ -n "$result" ] && break
  if stalled; then result="STALL"; break; fi
  timeout 2 tail -f /dev/null
done
# a script test keeps the game up while it presses through the script: wait for its own finish (the bag line)
if [ -n "$result" ] && [ -n "${RUNSCRIPT:-}" ] && [ -z "${SHOTDELAY:-}" ]; then
  while [ $(( $(date +%s) - start )) -lt "$(( LIMIT + ${RUNPRESS:-0} + 20 ))" ] && ! grep -q "after the script:" "$LOG"; do
    stalled && break
    timeout 2 tail -f /dev/null
  done
  [ "${SHOT:-0}" = 1 ] && SHOTDELAY=0
fi
# a music tour plays after the RESULT line: wait for its end
if [ -n "$result" ] && [ -n "${BGMTOUR:-}" ]; then
  while [ $(( $(date +%s) - start )) -lt "$LIMIT" ] && ! grep -q "\[MUSIC\] tour done" "$LOG"; do
    stalled && break
    timeout 2 tail -f /dev/null
  done
fi
if [ -n "$result" ] && [ "${SHOT:-0}" = 1 ]; then
  [ -n "${SHOTDELAY:-}" ] && [ "${SHOTDELAY}" != 0 ] && timeout "${SHOTDELAY}" tail -f /dev/null
  D="${SHOTDIR:-/tmp/claude-1000/s/361572701470/scratchpad}"; mkdir -p "$D"
  W=$(xdotool search --name "^FINAL FANTASY V$" | head -1)
  [ -n "$W" ] && import -window "$W" "$D/autotest_full.png" && magick "$D/autotest_full.png" -resize 50% "$D/autotest.png" && echo "screenshot: $D/autotest.png"
fi
python3 tools/setcfg.py AutoTest Run Off >/dev/null
python3 tools/setcfg.py AutoTest StartMap 0 >/dev/null
python3 tools/setcfg.py AutoTest StartPoint 0 >/dev/null
python3 tools/setcfg.py AutoTest Battle 0 >/dev/null
python3 tools/setcfg.py AutoTest EnemyHpPercent 0 >/dev/null
python3 tools/setcfg.py AutoTest PartyRefill false >/dev/null
python3 tools/setcfg.py AutoTest Walk false >/dev/null
python3 tools/setcfg.py AutoTest OpenMap false >/dev/null
python3 tools/setcfg.py AutoTest OpenMenu false >/dev/null
python3 tools/setcfg.py AutoTest SkipOpeningAt 0 >/dev/null
python3 tools/setcfg.py AutoTest OpeningFrom 0 >/dev/null
python3 tools/setcfg.py AutoTest ShotEvery 0 >/dev/null
python3 tools/setcfg.py AutoTest MenuShot -1 >/dev/null
python3 tools/setcfg.py AutoTest MenuKeys "" >/dev/null
python3 tools/setcfg.py AutoTest MainMenuKeys "" >/dev/null
python3 tools/setcfg.py AutoTest Milestones "" >/dev/null
python3 tools/setcfg.py AutoTest JobLevels "" >/dev/null
python3 tools/setcfg.py AutoTest RunScript "" >/dev/null
python3 tools/setcfg.py AutoTest Gil 0 >/dev/null
python3 tools/setcfg.py AutoTest Give "" >/dev/null
python3 tools/setcfg.py AutoTest SaveCheck false >/dev/null
python3 tools/setcfg.py AutoTest SaveKeep "" >/dev/null
python3 tools/setcfg.py AutoTest SaveLoad "" >/dev/null
python3 tools/setcfg.py AutoTest TitleConfig false >/dev/null
python3 tools/setcfg.py AutoTest Vehicle "" >/dev/null
python3 tools/setcfg.py AutoTest RunAt "" >/dev/null
python3 tools/setcfg.py AutoTest RunDelay 4 >/dev/null
python3 tools/setcfg.py AutoTest Leader 0 >/dev/null
python3 tools/setcfg.py AutoTest SceneSkip false >/dev/null
python3 tools/setcfg.py AutoTest BgmTour "" >/dev/null
python3 tools/setcfg.py AutoTest BgmKeep true >/dev/null
python3 tools/setcfg.py AutoTest Trace true >/dev/null
python3 tools/setcfg.py AutoTest RunPress 0 >/dev/null
python3 tools/setcfg.py AutoTest Flags "" >/dev/null
python3 tools/setcfg.py AutoTest Magic "" >/dev/null
python3 tools/setcfg.py AutoTest Items "" >/dev/null
python3 tools/setcfg.py AutoTest FirstJob 0 >/dev/null
python3 tools/setcfg.py AutoTest Cast "" >/dev/null
python3 tools/setcfg.py AutoTest BattleKeys "" >/dev/null
# let the mod hold and quit by itself, then make sure
for _ in 1 2 3 4 5 6 7 8; do pgrep -f "$P" >/dev/null || break; timeout 1 tail -f /dev/null; done
pkill -f "$P"

echo "== steps"
grep -E "\[AUTOTEST [0-9.]+\] (step|title state|New Game|party confirmed)" "$LOG" | sed 's/^\[Info *:FFV FF1 Mod\] //'
echo "== errors"
grep -E "^\[(Error|Fatal)" "$LOG" | cut -c1-300 | head -10
if [ -n "$TAGS" ]; then echo "== $TAGS"; grep -E "\[($TAGS)" "$LOG" | sed 's/^\[Info *:FFV FF1 Mod\] //' | cut -c1-300 | tail -40; fi
echo "== result"
echo "${result:-NO RESULT within ${LIMIT}s}" | sed 's/^\[Info *:FFV FF1 Mod\] //'
