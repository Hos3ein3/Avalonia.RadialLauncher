# Bazzite (Linux)

Three questions and answers.

Legend: [VERIFIED] = found in documentation. [TEST] = try it on your machine first.

---

## Question 1: Can a PS5 controller control media (play, pause, +10 s, -10 s) and move the mouse?

Yes. PS5 and Xbox controllers work on Bazzite; Steam Input can also remap buttons.

Own program:
1. Read the controller with SDL3 (named buttons) or a HID library (raw bytes).
2. Media: `playerctl play-pause`, `playerctl position 10+`, `playerctl position 10-` (uses MPRIS; Spotify and most browsers support it). [TEST]
3. Keys and mouse: create a virtual device with uinput (needs permission, for example a udev rule). [TEST]
4. YouTube +/-10 s: `playerctl position` if the browser exposes MPRIS, or send J / L keys. [TEST]

Bazzite is immutable: install tools with Flatpak, Homebrew or distrobox. [TEST]

What are HID and SDL?
- HID is the standard way input devices talk to a PC (packets of bytes called reports).
- SDL reads gamepads and gives named buttons (South, East, Start, Back, Guide). Its gamepad API maps many controllers with built-in mappings. [VERIFIED]

---

## Question 2: Can I remap the Xbox button or a PS5 button to open a program?

- Input Remapper: map a controller button to F13, then add a desktop shortcut (Settings -> Keyboard -> Shortcuts) that runs your program on F13. [VERIFIED: Input Remapper supports joysticks, triggers and keys]
- Steam Input: has a Guide-button chord layout for global bindings. Running a custom command from it: [TEST]
- Own SDL3 listener: SDL has a GUIDE button, plus Back and Start. Linux usually reports the Xbox/PS button more often than Windows. [TEST]
- Steam may take the Guide button first. Turn off Steam's Guide action if it conflicts.
- Use a chord (for example Back + Start) to avoid accidents in games.

---

## Question 3: How do I record an air mouse button and remap only that button, not the whole system?

Check first: the colored air mouse buttons are usually IR (infrared). Flirc is an IR receiver (not RFID). If the PC shows nothing when you press them, they cannot be remapped. Use a button the PC does see (for example the normal right click) and filter by device, so the touchpad and other mice keep their normal behavior.

Step 1: Record the button:
```
sudo evtest
```
Choose the air mouse (it can create 2-3 devices: mouse, keyboard, consumer control). Press the button. Look for `EV_KEY` names (for example `BTN_RIGHT`) or `MSC_SCAN` values. If `evtest` is missing, run it in distrobox. [TEST]

Step 2, Option A: Input Remapper (GUI, per device) [VERIFIED]
1. Install Input Remapper (use the method the Bazzite docs recommend).
2. Select the AIR MOUSE in the device list, not the touchpad.
3. New preset: record the button as input, set the output to `F13`.
4. Apply the preset and enable autoload for that device.
5. Settings -> Keyboard -> Shortcuts: add a custom shortcut, command = your program, key = F13.
6. Reboot and test. Some Bazzite users had to start Input Remapper manually after boot. [VERIFIED]

Option B: evsieve (terminal). It reads one device such as `/dev/input/by-id/<air-mouse>`. With `grab`, only that device is changed. Write the command from the evsieve README. [VERIFIED idea]

Option C: hwdb (for keyboard-style scan codes). Used by a Bazzite user for an air mouse remote. Create `/etc/udev/hwdb.d/90-airmouse.hwdb`:
```
evdev:input:b0003v<VID>p<PID>*
 KEYBOARD_KEY_<scancode>=f13
```
Then:
```
sudo systemd-hwdb update
sudo udevadm trigger
```
VID/PID from `lsusb`, scan code from `evtest`. Bind F13 in desktop shortcuts as in Option A.
