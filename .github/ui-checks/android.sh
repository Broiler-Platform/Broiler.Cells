#!/bin/bash
# Uses the package on an emulated phone and takes a picture after each step. Positions are in the units of the layout,
# counted from the lower edge of the status bar.
set -uo pipefail
out=$PWD/artifacts/android; mkdir -p "$out"
export PATH=$PATH:$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$ANDROID_HOME/cmdline-tools/latest/bin
export ANDROID_AVD_HOME=$HOME/.android/avd; mkdir -p "$ANDROID_AVD_HOME"
image="system-images;android-${API:-36};google_apis;x86_64"

yes 2>/dev/null | sdkmanager --licenses > /dev/null
sdkmanager "platform-tools" "emulator" "$image" > "$out/sdk.log" 2>&1 || tail -5 "$out/sdk.log"
echo no | avdmanager create avd --force -n cells -k "$image" -d pixel_6 2>&1 | tail -3
config=$ANDROID_AVD_HOME/cells.avd/config.ini
[ -f "$config" ] || { echo "No device. Found: $(find "$HOME" -name '*.avd' 2>/dev/null)"; tail -5 "$out/sdk.log"; exit 1; }
sed -i '/^hw.keyboard=/d' "$config"; echo 'hw.keyboard=no' >> "$config"
emulator -avd cells -no-window -no-audio -no-boot-anim -no-snapshot -camera-back none -camera-front none -gpu swiftshader_indirect -memory 4096 > "$out/emulator.log" 2>&1 &
timeout 400 adb wait-for-device shell 'while [ "$(getprop sys.boot_completed)" != 1 ]; do sleep 1; done' || { tail -20 "$out/emulator.log"; exit 1; }
for scale in window_animation_scale transition_animation_scale animator_duration_scale; do adb shell settings put global $scale 0; done
adb shell settings put secure show_ime_with_hard_keyboard 1
adb shell locksettings set-disabled true > /dev/null 2>&1; adb shell wm dismiss-keyguard
adb install -r src/Broiler.Cells.Android/bin/Release/net10.0-android36.0/org.broiler.cells-Signed.apk || find . -name "*.apk" | head

info() { adb shell dumpsys window 2>/dev/null | tr -d '\r'; }
measure() {
  density=$(adb shell wm density | tr -d '\r' | tail -1 | grep -oE '[0-9]+$')
  top=$(info | grep -oE '(type=statusBars|ITYPE_STATUS_BAR) frame=\[0,0\]\[[0-9]+,[0-9]+\]' | head -1 | sed -E 's/.*,([0-9]+)\]$/\1/')
  left=0; echo "density $density, status bar ${top:-?}, $(adb shell wm size | tr -d '\r' | tr '\n' ' ')"
}
at() { awk "BEGIN { printf \"%d %d\", $left + $1 * $density / 160, ${top:-0} + $2 * $density / 160 }"; }
tap() { adb shell input tap $(at $1 $2); sleep 1; }
twice() {
  local p=$(at $1 $2)
  if [ "${API:-36}" -ge 33 ]; then adb shell "input tap $p; input tap $p"; else adb shell "input tap $p & input tap $p & wait"; fi # Starts slowly there.
  sleep 1.5
}
key() { for k in "$@"; do adb shell input keyevent $k; done; sleep 1; }
start() { adb shell monkey -p org.broiler.cells -c android.intent.category.LAUNCHER 1 > /dev/null 2>&1; sleep 8; }
shot() {
  adb shell log -t CellsTrace "==== $1"
  adb exec-out screencap -p > "$out/$1.png"
  echo "$1: keyboard $(adb shell dumpsys input_method | tr -d '\r' | grep -oE 'mInputShown=[a-z]+' | head -1 | cut -d= -f2) $(info | grep -oE 'type=ime frame=\[[0-9,]+\]\[[0-9,]+\] visible=[a-z]+' | head -1), in front $(info | grep -oE 'mCurrentFocus=[^}]*' | head -1 | sed 's/.* //')"
}

raw() { adb shell input tap $1 $2; sleep 0.5; } # A key of the on-screen keyboard, in pixels.

start; measure; shot 01-start

# An attached keyboard, before any text box was used: type on the sheet, move, and delete.
tap 200 440; adb shell input text 42; key KEYCODE_ENTER; shot 01x-keys-on-sheet
key KEYCODE_FORWARD_DEL; key KEYCODE_DPAD_UP; shot 01y-keys-deleted
adb shell input keycombination KEYCODE_ALT_LEFT KEYCODE_E 2> /dev/null; adb shell input text Angel; key KEYCODE_ENTER; shot 01z-accent
adb shell input keycombination KEYCODE_CTRL_LEFT KEYCODE_Z 2> /dev/null; sleep 1

# Change the text of a cell in the formula bar, with the on-screen keyboard only.
tap 104 244; tap 300 93; sleep 1; shot 01a-edit-paper
raw 225 1873; sleep 1; shot 01b-append-s
raw 992 2179; sleep 1; shot 01c-enter
tap 104 272; tap 300 93; sleep 1; raw 992 2179; sleep 1; shot 01d-enter-without-change

# Type into a cell and leave it by touching another one. Type again and take a letter back.
twice 296 272; raw 460 1865; raw 808 1712; shot 02-typed-by-touch
tap 104 328; sleep 1; shot 03-touched-elsewhere
twice 296 300; raw 460 1865; raw 808 1712; raw 992 2032; shot 03a-backspace
raw 992 2179; sleep 1; shot 03b-enter-by-touch
# Take a suggestion of the keyboard, and let it correct "Teh".
twice 296 356; sleep 2; raw 460 1865; raw 808 1712; sleep 1; raw 540 1585; shot 03c-suggestion
raw 486 1712; raw 270 1712; raw 648 1865; sleep 1; shot 03d-teh; raw 540 2179; sleep 1; shot 03d-corrected
raw 992 2179; sleep 1; shot 03e-entered
twice 200 700; adb shell input text low; sleep 1; shot 04-low-cell
raw 992 2179; shot 05-low-entered
key KEYCODE_DPAD_RIGHT; adb shell input text 17; key KEYCODE_ENTER; adb shell input text lower; key KEYCODE_ENTER; shot 05x-keys-again
adb shell settings put system font_scale 1.15; sleep 3; adb shell cmd locale set-app-locales org.broiler.cells --locales de-DE 2>/dev/null; sleep 3; shot 05a-font-and-language
adb shell settings put system font_scale 1.0; sleep 3
tap 332 14; key KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_ENTER; shot 06-validation
key KEYCODE_BACK; shot 07-back; sleep 6; shot 07b-later
key KEYCODE_BACK; shot 08-back
key KEYCODE_BACK; shot 09-back
key KEYCODE_BACK; shot 10-back
key KEYCODE_HOME; start; shot 11-returned
adb shell settings put system accelerometer_rotation 0; adb shell settings put system user_rotation 1; sleep 4; shot 12-landscape; sleep 6; shot 12b-later
adb shell input keycombination KEYCODE_CTRL_LEFT KEYCODE_H; sleep 2; shot 13-landscape-replace
key KEYCODE_BACK; key KEYCODE_BACK; adb shell settings put system user_rotation 0; sleep 3; shot 14-portrait; sleep 6; shot 14b-later
key KEYCODE_BACK; shot 15-question
key KEYCODE_TAB; shot 15a-tab; sleep 3; shot 15b-later
key KEYCODE_ENTER; sleep 2; shot 16-discarded-by-key
start; twice 296 272; raw 460 1865; raw 992 2179; key KEYCODE_BACK; shot 16a-question
tap 250 459; sleep 2; shot 16b-discarded-by-touch
adb shell am force-stop org.broiler.cells; adb shell wm size 720x1280; adb shell wm density 320; sleep 3
start; measure; shot 17-small
tap 332 14; key KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_DPAD_DOWN KEYCODE_ENTER; sleep 1; shot 18-small-validation
echo "--- trace"; adb logcat -d -s CellsTrace:V | tr -d '\r' | grep -v invalidated | sed -E 's/^[0-9-]+ ([0-9:.]+) .*CellsTrace: /\1 /' | uniq -c -f1 | cut -c1-120 | head -700
echo "--- crashes"; adb logcat -d -b crash | cut -c1-220 | head -60
adb emu kill > /dev/null 2>&1

# The pictures as text, for readers who only have the log.
sudo apt-get update -qq > /dev/null 2>&1; sudo apt-get install -y -qq imagemagick 2>&1 | tail -2
for file in "$out"/*.png; do
  convert "$file" -resize 50% +dither -colors 128 "png8:$file.small" && echo "PICTURE $(basename "$file")" && base64 -w 4000 "$file.small" | sed 's/^/DATA /'
  rm -f "$file.small"
done
exit 0
