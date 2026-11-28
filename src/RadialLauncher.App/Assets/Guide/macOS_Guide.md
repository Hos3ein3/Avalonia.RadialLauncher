# macOS

Three questions and answers.

Legend: [VERIFIED] = found in documentation. [TEST] = try it on your machine first.

---

## Question 1: Can a PS5 controller control media (play, pause, +10 s, -10 s) and move the mouse?

Yes. macOS supports DualShock 4, DualSense and Xbox controllers through Apple's Game Controller framework. [VERIFIED] Pair them in System Settings -> Bluetooth. SDL3 also works on macOS.

Own program:
1. Read the controller with SDL3 (named buttons) or a HID library (raw bytes).
2. Spotify: AppleScript, `osascript -e 'tell application "Spotify" to playpause'` (also `next track`, `previous track`). [TEST]
3. Any player: macOS media keys are system events, not normal key codes. Send them with a small native helper. [TEST]
4. Mouse: CGEvent mouse events. Needs Accessibility permission (System Settings -> Privacy & Security). [TEST]
5. YouTube +/-10 s: send J and L keys to the browser. [TEST]

What are HID and SDL?
- HID is the standard way input devices talk to a computer (packets of bytes called reports).
- SDL reads gamepads and gives named buttons (South, East, Start, Back, Guide). [VERIFIED]

---

## Question 2: Can I remap the Xbox button or a PS5 button to open a program?

- The PS button already opens the Games app on macOS. A user report says this Terminal command stops it (log out and in): [VERIFIED by user report]
```
defaults write com.apple.GameController bluetoothPrefsShareLongPressSystemGestureMode -integer -1
```
It also disables the Share button gesture.
- Own listener (SDL3 or the GameController framework): when your chord is pressed (for example Options + Create), start your program. [TEST]
- Xbox: the Home/Guide button may be reported on some setups. If not, use a chord (Menu + View). [TEST]

---

## Question 3: How do I record an air mouse button and remap only that button, not the whole system?

Check first: the colored air mouse buttons are usually IR (infrared). Flirc is an IR receiver (not RFID). If the PC shows nothing when you press them, they cannot be remapped. Use a button the PC does see (for example the normal right click) and filter by device, so the touchpad and other mice keep their normal behavior.

Tool: Karabiner-Elements (free). It can change events for one device using conditions. [VERIFIED]

Step 1: Record the button
1. Open Karabiner-EventViewer.
2. Turn on "Temporarily turns off all Karabiner-Elements modifications", so raw hardware events show. [VERIFIED]
3. Press the button. Note the `pointing_button` (for example `button2`), `key_code` or `consumer_key_code`.
4. In Karabiner-Elements Settings -> Devices, note the vendor_id and product_id of the air mouse.

Step 2: Rule for that device only. Save as `~/.config/karabiner/assets/complex_modifications/airmouse.json` and enable it. [structure VERIFIED; check names in EventViewer]
```json
{
  "title": "Air mouse runs a program",
  "rules": [{
    "description": "Air mouse button -> run program",
    "manipulators": [{
      "type": "basic",
      "from": { "pointing_button": "button2" },
      "to": [{ "shell_command": "open -a 'Program' --args --show" }],
      "conditions": [{
        "type": "device_if",
        "identifiers": [{ "vendor_id": 1234, "product_id": 5678, "is_pointing_device": true }]
      }]
    }]
  }]
}
```
Replace vendor_id and product_id. Other mice and the trackpad keep normal behavior, because the condition matches only this device. If the program is already running, `open --args` may not pass the arguments again. [TEST]

Alternatives: Hammerspoon or BetterTouchTool can run commands on mouse buttons, but filter by device less clearly. [TEST]
