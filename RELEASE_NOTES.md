# WorkspaceOS 5.2.6 — GPU on the bar, honest Settings, Focus Mode removed

A small release: the GPU reading is back on the bar and stays put on a narrow one,
the Top Bar settings finally describe what the bar actually does, and the separate
Focus Mode is gone.

## GPU on the bar

- The bar draws a **GPU** chip beside memory and CPU, with the same eased digits
  and progress underline as the other readings (the full load, VRAM and
  temperature panel is still a click away).
- **A narrow bar no longer swallows it.** Bars under 1700 DIP — a 1920 px screen at
  125% is 1536 — trimmed their widget list, so a widget moved to the left island
  disappeared. GPU is now in the compact set, and any pill the user places by hand
  keeps its side even when the bar trims everything else.
- The left island reads in a fixed order — status, memory, CPU, GPU, volume, AI
  usage — so a pill moved there lands where it reads instead of at the tail.

## Settings

- The **Top Bar** tab now matches the bar: which forms exist, that the module list
  is the right dock of Full / Fit / Dock / Notch (Shibumi takes its widgets from the
  plugin page), the complete module token list, the rule that a module without a
  sensor is skipped rather than drawn empty, and what a narrow bar keeps.
- New **24-hour clock** toggle beside "Show seconds"; it applies on Save, no
  restart.
- The Shibumi tab now describes the island layout the bar actually ships.

## Focus Mode removed

- The standalone Focus Mode — its window, service, settings tab, config section and
  the `Win+F1` binding it took — is gone. The bar, workspaces and hotkeys are
  otherwise unchanged.
- On first launch the stale `FocusMode` binding is removed from your hotkey list
  (and the log says so), so `Win+F1` is free to bind again.

## Smaller

- GPU engine counters are cached and reused per sample instead of being rebuilt
  every tick, dead counters are disposed, and VRAM is still read when no 3D engine
  is active.
- The bar menu's **BAR FORM** "next ›" cycles Shibumi → Full → Fit → Dock → Notch
  instead of jumping straight to Full.

## Installing

Download **WorkspaceOS-Setup.exe** (per-user, no admin, bundles the AutoHotkey
runtime) or the **portable zip**. The installer is unsigned, so Windows SmartScreen
asks once: **More info → Run anyway**. Building from source needs no admin and
skips that prompt, but it compiles, so it takes a few minutes.

The themed taskbar and Explorer glass need [Windhawk](https://windhawk.net) plus
its **Windows 11 Taskbar Styler** and **Windows 11 File Explorer Styler** mods,
installed from Windhawk's own mod list (it has no command-line installer). After
that, one elevated run of `tools\apply-windhawk-taskbar.ps1` — shipped in the
installer and the zip — applies the theme's glass and registers the task that
keeps it following every theme change. Without Windhawk the app is unchanged.
