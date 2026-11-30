# WorkspaceOS 5.2.7 — bar restored, case-insensitive module tokens, Kanagawa default

A small corrective release: the bar goes back to its 5.2.5 styling, module tokens
typed in any case now work, and new installs default to the Kanagawa theme.

## Bar

- The bar reverts to its **pre-5.2.6 styling**: the 5.2.5 compact priority lists
  are back and the **BAR FORM** "next ›" jumps to Full again.
- The **GPU chip stays right after CPU** on the left island, with the same eased
  digits and progress underline as the other readings.
- A widget placed by hand on the Shibumi page still keeps its side on a narrow bar
  (under 1700 DIP) instead of being trimmed away.

## Settings

- Module tokens are now **case-insensitive**: typing `cpu, gpu` draws the same
  chips as `CPU, GPU`. Saving from Settings rewrites the list in the canonical
  spelling, so `config.json` never holds a casing the bar ignores.
- The Top Bar tab's token list and 24-hour clock toggle are unchanged.

## Theme

- New installs default to **Kanagawa** instead of Gold Rush. Existing configs keep
  whatever theme they already have.

## Installing

Download **WorkspaceOS-Setup.exe** (per-user, no admin, bundles the AutoHotkey
runtime) or the **portable zip**. The installer is unsigned, so Windows SmartScreen
asks once: **More info → Run anyway**. Building from source needs no admin and
skips that prompt, but it compiles, so it takes a few minutes.

The themed taskbar and Explorer glass need [Windhawk](https://windhawk.net) plus
its **Windows 11 Taskbar Styler** and **Windows 11 File Explorer Styler** mods,
installed from Windhawk's own mod list (it has no command-line installer). After
that, one elevated run of `tools\\apply-windhawk-taskbar.ps1` — shipped in the
installer and the zip — applies the theme's glass and registers the task that
keeps it following every theme change. Without Windhawk the app is unchanged.
