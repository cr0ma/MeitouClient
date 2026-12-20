# Android

`src/Meitou.Android` builds the game for android-arm64 (target: Pixel 9, Mali-G715, Vulkan 1.4). It is a prototype: one full-screen
`SurfaceView`, the game's own Vulkan device drawing into it, and the platform checks below. The world, the interface and touch input do not run
on the phone yet.

## Building

Needs the `android` workload (`dotnet workload install android`), an Android SDK with the platform the workload asks for (API 37 with SDK pack
37.2.65), a JDK 21, and once, the NDK with CMake and Ninja for the native libraries. The project is not in `MeitouClient.slnx`, so the
solution builds without the workload.

```
ANDROID_NDK_HOME=<ndk> tools/scripts/build-native-android.sh   # android-runtime/arm64-v8a: shaderc, OpenAL Soft
dotnet publish src/Meitou.Android -c Release -p:AndroidSdkDirectory=<sdk>
adb install src/Meitou.Android/bin/Release/net11.0-android/android-arm64/publish/io.github.meitouclient-Signed.apk
```

The APK is signed with the SDK's debug key. Minimum Android 13 (API 33); the manifest requires Vulkan 1.3.

## How it is put together

- **Sources.** The project compiles `src/Meitou.Game`'s sources itself (not a reference: Meitou.Game is a `net11.0` executable with ASP.NET
  Core), less the Metal backend and the ASP.NET Core part of `Administration/`; `Administration/AdminSite.cs` here keeps the headless loop
  compiling and never starts a dashboard. Core, Data, Simulation and Lua are referenced unchanged. Packages and embedded assets come from
  `Meitou.Game.Shared.props`, which both projects import.
- **Runtime.** **Verified** (build, .NET SDK 11.0.101): `net11.0-android` runs on CoreCLR, not Mono: the APK carries `libcoreclr.so` and
  `libclrjit.so`, and the SDK refuses `RunAOTCompilation` (XA1044). The project turns trimming and ReadyToRun off so that reflection (code
  mods, MoonSharp) and Harmony see the same JIT-compiled code as on the desktop.
- **Window.** `AndroidWindow` takes the `ANativeWindow` of the view's `Surface` (libandroid) and makes the Vulkan surface with
  VK_KHR_android_surface; `AndroidDisplay` passes it to `VulkanDevice` through `VulkanDeviceOptions.CreateSurface`, then uses the desktop's
  `GpuContext` and `VulkanPresenter` on a thread of its own. The device and surface are gone before `surfaceDestroyed` returns.
- **Native libraries.** `tools/scripts/build-native-android.sh` builds shaderc v2026.5 (with the glslang, SPIRV-Tools and SPIRV-Headers
  commits its DEPS names) and OpenAL Soft 1.25.2 (OpenSL ES backend) with the NDK for API 33, 16 KB page alignment, static libc++; the build
  stops without them.
- **Harmony.** `Patching/AndroidHarmony.Install` gives the MonoMod merged into Lib.Harmony 3.0.0-rc.7 a system of its own (`AndroidSystem`)
  before the first patch, through MonoMod's internal `PlatformTriple.SetPlatformTriple` (made reachable by Krafs.Publicizer). MonoMod
  detects Android (`/data` and `/system/build.prop`) and has no system for it (`CreateCurrentSystem` throws `NotImplementedException`); its
  Linux system needs glibc (`__errno_location`, glibc's `sysconf` numbers, a glibc helper library in `/tmp`). `AndroidSystem` uses bionic's
  `mmap`/`mprotect`, flushes the instruction cache with its own arm64 routine, finds unreadable pages by `write` to a pipe (`EFAULT`), and
  names the JIT `libclrjit.so` (mapped from the APK, so `/proc/self/maps` shows only `base.apk`). It has no native exception helper: an
  exception thrown inside the JIT hook itself does not cross native frames. MonoMod's arm64 and CoreCLR 11 parts are used unchanged.
- **Launch preset.** `MainActivity.LaunchArguments` is `--low-end --texture-quality 4 --render-scale 0.67`, parsed by the desktop's `GameOptions` and
  `WorldOptions`.

## Running the game

`AndroidGame` starts the game when Kenshi's install is in the app's external files folder (`Android/data/<app id>/files/Kenshi`, with `data/`,
`mods/`, `locale/`, the `.cfg` files and `kenshi_x64.exe` (the sound codebooks are read from it; without it there is no audio) copied from a PC install, e.g. with `adb push`): `KENSHI_PATH` points there, the data folder (settings,
saves, `log.txt`) is `files/Meitou`, and `Program.Run` runs on a 16 MB stack with the launch preset plus `--headless --new-game` (or the
lines of `files/args.txt`; `--no-gpu` runs the simulation alone) and the control channel in `files/control` ([agent playtest](agent-playtest.md),
driven with `adb shell`). The app ends with the game (Exit, an error) and leaves how it ended in `files/Meitou/last-exit.txt`. Drawn, the game starts with the view's first surface and shows its frames there: `VulkanDisplay.External`
(`ExternalSurface`) gives a display without a window the surface, its instance extensions and its size, and the game loop draws as headless
into the presenter's backbuffer, with the audio on (`--headless` alone turns it off; `GameSound.Unheard`). When the view's surface goes (background, recent apps, the screen off) the game gives it back
(`ExternalSurfaceGate`: the display drops its swapchain and Vulkan surface at its next frame, within 3 s, and draws nothing meanwhile; the
world keeps running) and takes the view's next one; a game that does not let go in time, in a long load step, ends with the app.

**Verified** on the Pixel 9 (new game, world live): after Home and after the recent apps the same game is back, its picture within 3 s, PSS
unchanged at 5.4 GB, the world ticking meanwhile (about 13 ticks/s behind Home, 30 in the recent apps); Home during the loading screen ends
the app cleanly. The back gesture closes the inventory, the stats and the map and leaves the app open. A 250 px two-finger drag up the
screen moves the ground about 250 px.

**Verified** on the Pixel 9 above (a cold start, Steam's 11.47 GB install copied): the world is live about 33 s after launch; a new game ticks
at 29.9 ticks/s at 1x and 149.2 at 5x in the start zone and 29.5 at 1x in Squin with 56 characters; the process's PSS peaks at 2.5 GB;
a move order arrives and `quit` ends with exit code 0.

### Drawing

**Verified** on the Pixel 9 (cold starts, `--headless --new-game`, screenshots through the control channel): with every segment recorded
inline (`Recording.Mode` 0) and no GPU timestamps (`Recording.Timestamps` off), the game draws the world for over 2 minutes at the start town
and near Squin (terrain, characters, buildings, lights, interface) at 29 ticks/s, 15-16 ms CPU a frame, PSS peaking at 6.1 GB, thermal
status 1. With timestamps the Mali driver crashes (null dereference in `write_timestamp` / `process_timestamp_disjoint`) inside a rendering
instance, inline or in a secondary; with secondaries recorded on the job threads (mode 2) the driver aborts on a double free in
`vkDestroyCommandPool` within seconds. `AndroidGame` sets mode 0 and no timestamps.

### Touch

`TouchGestures` turns the view's touches into the mouse's steps, which the game loop plays at each frame through the pointer's own path
(`TouchFeed`, `GameLoop.StepTouch`: a press or release a frame after the move before it, as the control channel's `click`):

| Gesture | Step |
|---|---|
| tap | left click |
| drag | left button held from the start point (box selection, dragging a window or an item) |
| rest 0.4 s, then lift | right button held until the lift (a target's menu) |
| tap with two fingers | right click between them (move, the target's default order) |
| drag with two fingers | the camera pans: the ground follows the fingers |
| pinch | the wheel, one notch per 10 % of the screen's height (zoom, or the list under the fingers) |
| twist | the view turns |

Android's back gesture is Escape to the game's interface (`BackGesture`): left to the system it would end the app and the unsaved game with it.

**Verified** on the Pixel 9 (new game at the start town, one finger through `adb shell input`, two through a virtual touch screen, screenshots
before and after): a tap opens and closes the inventory from its button; a drag draws the selection box; a long press on the ground sends the
character there and on a character opens its menu, which picks the row the finger is lifted on; a two-finger tap sends the character there;
a 400 px two-finger drag across moves the ground 392 px; pinching out zooms in; a 60° twist turns the scene 60° the same way.

### Typing

`GameView` (the surface view) takes the system's on-screen keyboard: while a text field of the game takes the keys (`KeyboardFeed.TextWanted`,
`GameLoop.TextFieldFocused` at each frame) the keyboard is shown, and hidden once none does; a tap brings it back after Back closed it. The keyboard
is asked for plain text without suggestions (the visible-password variant: each character is committed as it is typed), no full-screen editor in
landscape, Done as Enter. Committed text, erases and keys go through `KeyboardFeed` to the game loop, which plays them at each frame as a hardware
keyboard's (`StepKeyboard`: the typed-character path, and a key down and up through `OnScreenKeyboard`, a keyboard with nothing held).
A hardware keyboard's characters, erase, Enter, arrows, Home, End and Tab go the same way.
The keyboard's height (the IME inset, read with the poll) is `KeyboardFeed.CoveredHeight`: a Meitou window with a box being edited rises
until the box is 24 px above the keyboard (`KeyboardLift`: the Multiplayer window, the message box's text prompt). With `--touch-ui` the
Multiplayer window is a touch panel ([touch HUD](touch-hud.md), "Main menu"); its desktop layout, behind Advanced options, is drawn as
large as the screen allows (`MeitouDialogWidgets.FitScale`, about 1.4 times the desktop's scale on the Pixel 9).

### Multiplayer

The Multiplayer window works as on the desktop ([host and join](replication.md#host-and-join)), less Steam: the app has the `INTERNET`
permission, asks at start for Android 17's `ACCESS_LOCAL_NETWORK` (players on the same Wi-Fi), and the Host page offers UDP and TCP
(`HostTransports.All`). The build writes its commit into the assembly's metadata (`MeitouRevisionInMetadata`; a server refuses a client
whose commit is unknown). Join connects in the game's process. Host cannot start the game's
executable, so `MainActivity` sets `GameRelaunch.ServerStarter`: `AndroidHostedServer` starts `ServerService`, declared in the app's own
`:server` process (the build adds a runtime provider for it), with the server's command line, its environment, `KENSHI_PATH` and the data
folder in the intent, and binds it with `BIND_IMPORTANT` so the system keeps that process as it keeps the game's. The service runs
`Program.Run` on a 16 MB thread after Harmony's platform, writes the exit code to `server.exit` in the data folder and ends its process; the
server's `server.log` is beside `log.txt` there (`GameLog.Folder`). The server is seen through the process list (`<app>:server`) and that file,
and ended with `Process.killProcess`. The command line a relaunch reads is `Program.Run`'s (`Relaunch.Arguments`), not the process's.

**Verified** on the Pixel 9 (GrapheneOS, the app's Network and nearby-devices permissions granted, a desktop client on a PC on the same
Wi-Fi): Host with a new game over UDP started the `:server` process and the phone joined it as host; the PC client joined the phone's
address and its character showed on the phone; Main menu from the host saved the game and the `:server` process ended.

### The window

The activity is landscape (either side), with the system bars hidden and the camera cutout drawn over. The Pixel 9's surface reports
`currentTransform` Rotate90 with a `currentExtent` that is already landscape (2424x1080), and supports Identity: `VulkanPresenter` asks for
Identity where the surface has it (`ChooseTransform`), so the system's compositor turns the upright images, and then does not take the
driver's "suboptimal" answers as a reason to make the swapchain again.

**Verified** on the Pixel 9 (cold starts on the charger, drawn into the window with Identity, a new game at the start town with the same
camera, two runs a scale with 5 minutes between, read 1 and 2 minutes after the world is live; the game's limit is 30 frames a second):

| render scale | frames/s | driver wait, ms | frame's CPU with the wait, ms | SoC |
|---|---|---|---|---|
| 0.83 (the low-end preset's) | 18.2-18.6 | 21.9-24.3 | 37.0-40.2 | 50.7-52.5 °C |
| 0.75 | 19.4-29.9 | 7.1-21.0 | 22.2-36.7 | 49.2-52.5 °C |
| 0.67 | 29.8-30.0 | 1.2-2.3 | 15.5-17.0 | 48.9-50.4 °C |
| 0.5: visibly jagged edges | 29.8-30.0 | 0.4-0.6 | 14.1-14.5 | 46.8-47.9 °C |

The frame's own CPU time is 14-17 ms at every scale; the rest is the wait for the GPU, which 0.75 leaves at its limit (one run at 19-27,
the other at 30) and the launch preset's 0.67 clear of it. The interface is drawn at the screen's resolution at any scale. With
`preTransform` = `currentTransform` instead (the picture on its side and stretched) 0.83 ran at 25.3-26.4 against 16.8-19.2 in four alternated
runs: the compositor's rotation costs about 8 frames a second there. Recording the secondaries on one thread (`Recording.Mode` 1, no
timestamps) ran over 2 minutes without a crash at mode 0's rate.

## Checks on the phone

`PlatformChecks` writes each result to logcat (tag `DOTNET`, lines `android   ok …` / `FAIL …`) and to
`Android/data/io.github.meitouclient/files/checks.txt`. The screen is dark grey until the device is checked, then green when every check
passed, amber otherwise. Checked: a Harmony postfix applies; `GlslProgramCompiler` compiles a program with no cache; the native libraries `vulkan`, `shaderc_shared`, `openal`, `freetype`, `e_sqlite3`
load; the launch preset parses with low-end on; the GPU, driver and Vulkan version; BC, ASTC LDR and ETC2 support; `VulkanDevice.DescribeFeatures`.

## On the Pixel 9

**Verified** on a Pixel 9 (Android 17, Mali-G715 driver 54.3.0, Vulkan 1.4.343) with the prototype's checks: .NET 11.0.1 runs on Arm64; the
game's `VulkanDevice` accepts the GPU and the presenter makes a 2424x1080 `R8G8B8A8Unorm` FIFO swapchain of 6 images; `vulkan`,
`shaderc_shared`, `openal`, `freetype` and `e_sqlite3` load; `GlslProgramCompiler` compiles the check's program to SPIR-V; the Harmony
postfix applies; the launch preset parses with low-end on. The device has no BC, no ray query, no buffer device address, no memory budget and
no `fillModeNonSolid`; it has ASTC LDR, ETC2, tessellation, bindless, multi-draw indirect, push descriptors and fragment shading rate.
**Observed** with a patch test run on the phone outside the repo (4 KB pages, six cold starts): a prefix, instance postfix, transpiler and
finalizer apply, an exception from a patched method reaches its caller, a patched method runs 200,000 calls, a .NET method
(`StringBuilder.Clear`) patches, and unpatching restores the original. `build-native-android.sh` also runs unchanged from Git Bash on
Windows (NDK r30).

## What breaks

Each **Verified** by the Android build and the code named, or on the phone above.


- **Native packages.** Silk.NET.Shaderc.Native 2.23.0, Silk.NET.OpenAL.Soft.Native 1.23.1 and Silk.NET.SPIRV.Cross.Native 2.23.0 ship no
  `android-*` runtimes (hence the script); SQLite (`libe_sqlite3.so`) and FreeType (`libfreetype.so`) come with their packages. Shaders
  must compile on the phone: `GlslProgramCompiler` compiles GLSL built at run time, and its disk cache only skips programs already compiled.
- **BC textures.** Where the device has no `textureCompressionBC`, `VulkanDevice.DecodesBlocks` stores BC1-BC5/BC7 textures as RGBA8
  (`StoredFormat`, used by image and view creation) and the uploaders decode each block upload on the CPU first (`BlockDecoding`), so every
  renderer's stored-block path works unchanged, at 4-8 times the memory of the blocks and a CPU decode per upload. The Mali-G715 has no BC
  (above).
- **Command line.** Thirteen places read `Environment.GetCommandLineArgs()` (e.g. `GameLoop.CreateSettingsPanel` for `--low-end`), which
  holds no game arguments in an Android app.
- **Desktop-only code** compiles but must not run: the GLFW window (`VulkanDisplay.OpenWindow`), the console's stdin control channel
  (`GameConsole`), the bots' POSIX signals (`BotMode`), the Wayland path (`WaylandDesktop`). These are the analyser warnings the project
  silences (CA1416, IL3000, CA2255).

## Plan

### BC textures to ASTC

1. Convert on first start into a cache in the app's files folder, keyed by the file's path, size and modification time: BC1/BC2/BC3/BC7 to
   ASTC 4x4 (`VK_FORMAT_ASTC_4x4_*_BLOCK`), BC4/BC5 to EAC R11/RG11 (`VK_FORMAT_EAC_R11*` / `RG11*`), which hold the same one- and two-channel
   data. Encode from the decoded RGBA with Arm's astcenc (Apache-2.0) built for android-arm64, on worker threads, with a progress screen; the
   texture loaders read the cache in place of the `.dds` and keep their mip dropping. Mods' new or changed files are converted at the next start.
2. Add the ASTC and EAC formats to `GlConventions` and to the size tables (`WorldTextureCache.ChainBytes`); ASTC 4x4 is 16 bytes per block,
   as BC3.

### Kenshi's files from a PC install

1. The player copies the PC's Kenshi folder (with `data/` and `mods/`) to `Android/data/io.github.meitouclient/files/Kenshi` over USB; the
   app sets `KENSHI_PATH` to it before `GameInstall.Locate` and shows where to copy when `GameInstall.IsValid` fails.
2. Then an in-app import through Android's folder picker (`ACTION_OPEN_DOCUMENT_TREE`) that copies the same folders, for players without a PC
   cable.
3. `GameFiles.Resolve` already resolves case, as on Linux.

