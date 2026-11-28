# InputConfig for Windows 11 (x64)

A Windows port of the core of InputConfig. It reads the **same preset files** as the Mac app (one JSON file per preset), so you can
export a preset on a Mac and import it here. Anything this version cannot act on is kept in the file untouched, so saving a preset
on Windows never deletes rows or settings the Mac app put there.

This is a rewrite, not a recompile: the Mac app is about 161,000 lines of Swift on SwiftUI, AppKit, GameController, IOKit, CoreMIDI and
CGEvent, none of which exist on Windows. This folder holds the Windows foundation: the preset model, the mapping engine, the controller,
keyboard/mouse and MIDI layers, a command-line runner and a small WinUI 3 editor.

## What works

| Area | Windows support |
|---|---|
| Preset files | Read and write the Mac JSON format, including rows and fields from newer versions |
| Inputs | Xbox / XInput controller buttons, triggers, sticks, D-pad; MIDI notes, CC, pitch bend, aftertouch, program change, transport |
| Row options | Deadzone and outer deadzone, response curves, invert, full travel, toggle, turbo (rate, interval, jitter, max count), repeat count, tap vs hold, double and triple tap, chords (second control), ramp-up, haptics (rumble) |
| Macros | Tap, hold, release, wait, move-to steps; speed, jitter, loop, interrupt on release |
| Outputs | Keyboard keys (by scan code), mouse buttons, pointer motion, scrolling, scroll steps, pointer steps, type text, MIDI note/CC/program/transport out, system functions (volume, media, lock, open app/URL, task view, search, screenshot, dictation, magnifier), app actions (next/previous/activate preset, deactivate, pause, emergency stop, center pointer, precision while held) |
| Keys | Presets store USB HID codes; they map to Windows keys. Mac **Command** becomes **Ctrl** by default (Cmd+C is Ctrl+C), switchable to the Windows key |

## What is not here (yet)

* **PlayStation, Switch and other non-XInput controllers.** Use Steam Input, DS4Windows or similar to present them as an Xbox controller. Native HID reading (DualSense lightbar, touchpad, gyro, Edge paddles) is a separate piece of work.
* Mac-only inputs: trackpad and Force Touch, Tap the Mac, keyboard and mouse as inputs, screen regions and color/text watches, voice phrases, touchpad regions, stick regions and gestures, button sequences, gyro. Rows using them are listed as skipped when a preset runs and kept in the file.
* Mac-only outputs: Siri Shortcuts, brightness, light bar, Access controller profiles, absolute system volume, speech.
* The Live Visualizer, Smart Preset Maker, built-in presets, help guides, per-app auto-switching, menu bar mode, and the 26 translations.
* MIDI: Windows has no built-in virtual MIDI port. To send MIDI to a DAW, install a loopback driver such as loopMIDI. Output goes to MIDI device 0 for now (the command `inputconfig midi` lists devices).

## Build

Needs the .NET 8 SDK on Windows 11 x64.

```
cd windows
dotnet run  --project tests/InputConfig.Core.Tests             # 49 checks on the engine and preset files
dotnet publish src/InputConfig.App -c Release -r win-x64 -p:Platform=x64 --self-contained -o publish/app
dotnet publish src/InputConfig.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish/cli
```

`publish/app/InputConfig.exe` is the editor (unpackaged, no installer or certificate). `publish/cli/inputconfig.exe`:

```
inputconfig list                 presets in %APPDATA%\InputConfig\Presets
inputconfig show <preset|file>   print a preset's rows
inputconfig run  <preset|file>   run it until Ctrl+C
inputconfig import <file.json>   copy a preset (for example from a Mac) into the library
inputconfig midi                 list MIDI devices
```

The GitHub Actions workflow `.github/workflows/windows-build.yml` does all of the above on a Windows runner and uploads both as an artifact.

## Layout

```
src/InputConfig.Core               preset model, JSON, key map, mapping engine (no Windows dependencies)
src/InputConfig.Platform.Windows   XInput, SendInput, winmm MIDI, engine host thread
src/InputConfig.Cli                command-line runner
src/InputConfig.App                WinUI 3 editor
tests/InputConfig.Core.Tests       dependency-free test runner
```

## Notes

* Games that run as administrator ignore input from a normal process; run InputConfig as administrator for those.
* Anti-cheat software may block synthetic input.
* Pointer and scroll speeds use their own scale, not the Mac app's; adjust the row's speed value to taste.
