# Windows

Three questions and answers.

Legend: [VERIFIED] = found in documentation. [TEST] = try it on your machine first.

---

## Question 1: Can a PS5 controller control media (play, pause, +10 s, -10 s) and move the mouse?

Yes.

No-code: DS4Windows (open source, DualShock 4 and DualSense). It maps any input to keys, mouse actions or macros. The touchpad can act as a mouse: Touchpad tab, Output Mode = Mouse. [VERIFIED]

Own C# program:
1. Read the controller. The DualSense is not an XInput device. Use a HID library (you parse raw bytes yourself) or SDL3 (named buttons, easier).
2. Media keys: `SendInput` with `VK_MEDIA_PLAY_PAUSE` (0xB3); also next and previous track. [VERIFIED]
3. Mouse: `SendInput` mouse events from the stick values, with a dead zone.

```csharp
var input = new INPUT[2];
input[0].type = INPUT_TYPE.INPUT_KEYBOARD;
input[0].Anonymous.ki.wVk = VIRTUAL_KEY.VK_MEDIA_PLAY_PAUSE;
input[1] = input[0];
input[1].Anonymous.ki.dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP;
PInvoke.SendInput(input, Marshal.SizeOf<INPUT>());   // CsWin32 package
```

YouTube +10 / -10 s: there is no media key. Send the keys J (back 10 s) and L (forward 10 s). The browser page needs focus. [TEST]

What are HID and SDL?
- HID is the standard way input devices talk to a PC. A device sends small packets of bytes (reports).
- SDL is a library that reads gamepads and gives named buttons (South, East, Start, Back, Guide) for Xbox, PlayStation, Switch and more. [VERIFIED]

Tips: media keys work without focus; some apps (for example Teams) can steal them. Do not run DS4Windows and your own program on the same controller.

---

## Question 2: Can I remap the Xbox button or a PS5 button to open a program?

PS5 (DS4Windows):
1. Connect the DualSense and check it works in DS4Windows.
2. Profile -> Special Actions -> New Action.
3. Trigger: a chord such as PS + Options (avoids accidents).
4. Action type: Launch Program. Choose the program. Add arguments if the field exists, or use a .bat file. [TEST]
5. Enable the action and save the profile.

Xbox button:
- Windows opens Game Bar with it. Turn it off: Settings -> Gaming -> Game Bar -> "Open Game Bar using Xbox button on a controller".
- The normal XInput API does not report the Guide button (flag 0x0400 stays empty). [VERIFIED]
- Options: use a chord such as View + Menu, or try SDL's GUIDE button. [TEST]
- Windows 11 has a setting to use View + Menu as the Guide button in apps. [VERIFIED]

Own listener (works for both): a small SDL3 background program. When it sees the chord, it starts your program (`Process.Start`).

---

## Question 3: How do I record an air mouse button and remap only that button, not the whole system?

Check first: the colored air mouse buttons are usually IR (infrared). Flirc is an IR receiver (not RFID). If the PC shows nothing when you press them, they cannot be remapped. Use a button the PC does see (for example the normal right click) and filter by device, so the touchpad and other mice keep their normal behavior.

Step 1: Record the button (AutoHotkey v2):
```autohotkey
#Requires AutoHotkey v2.0
ih := InputHook("V")
ih.KeyOpt("{All}", "N")
ih.OnKeyDown := ShowKey
ih.Start()
ShowKey(ih, vk, sc) {
    id := Format("vk{:x}sc{:x}", vk, sc)
    ToolTip(GetKeyName(id) "`n" id)
    SetTimer(() => ToolTip(), -3000)
}
```
Press the button. Write down the vk/sc code. Backup: tray icon -> Open -> View -> Key history. [VERIFIED]

Step 2: Remap a keyboard-style key (all devices):
```autohotkey
vk5Dsc15D:: Run('"C:\Path\Program.exe" --show')
```
This affects every keyboard. For one device only, use Step 3.

Step 3: Only one device (AutoHotInterception, AHI) [VERIFIED: per-device, can block, supports AHK v2]
1. Install AutoHotkey v2.
2. Download AutoHotInterception (GitHub evilC/AutoHotInterception). Install the Interception driver as its readme says. Reboot.
3. Find the VID/PID: Device Manager -> Mouse -> Properties -> Details -> Hardware Ids (or use the AHI Monitor script).
4. Script (check button numbers in the repo's v2 examples):
```autohotkey
#Requires AutoHotkey v2.0
#include Lib\AutoHotInterception.ahk
AHI := AutoHotInterception()
mouseId := AHI.GetMouseId(0xVVVV, 0xPPPP)
AHI.SubscribeMouseButton(mouseId, 1, true, AirRight)   ; 1 = right, true = block
AirRight(state) {
    if state
        Run('"C:\Path\Program.exe" --show')
}
```
5. Put a shortcut to the script in `shell:startup`.
6. Keep a second USB mouse for the first test. Test with your games: a kernel driver may conflict with anti-cheat. [TEST]

Without a driver: Raw Input (`RegisterRawInputDevices`) tells you which device sent the click, but it cannot block the click. [VERIFIED]

Extra: long press opens the program, short press keeps the normal right click. [TEST]
