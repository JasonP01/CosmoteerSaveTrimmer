Disclaimer: This project was Assisted by Claude, all outputs were human reviewed

# Cosmoteer Save Trimmer

Makes Cosmoteer career saves smaller. It shows your galaxy map, and you pick which visited sectors to delete and which debris to clean out of the ones you keep.

Tested and working with saves from Cosmoteer **0.30.5a**, **0.30.4c** and **0.30.3d**. It's one small Windows app with nothing to install, and it doesn't need the game, a mod or a server.

## Why saves get so big

The game keeps every sector you've visited, down to the last scrap. After a long fight the current sector alone can hold hundreds of wreck pieces and thousands of loose items. Big saves take longer to save, to load, and to send to friends joining your game.

| Save | Before | After | What was removed |
| --- | --- | --- | --- |
| Late career, one sector | 7.3 MB | 1.9 MB | All debris; every sector kept |
| Early career, two sectors | 5.0 MB | 3.9 MB | Items, scraps and asteroid pieces; both sectors kept |
| The same early save | 5.0 MB | 1.7 MB | All debris and the old sector |

## Use

1. Download `CosmoteerSaveTrimmer.exe` from the [latest release](../../releases/latest) and run it. It works on Windows 11 and on Windows 10 from version 1903. If Windows shows a blue "Windows protected your PC" window, click **More info → Run anyway**. It shows that because the file isn't signed: signing costs money, and this is a free project.
2. Open a save, or drag one onto the window.
3. Click a sector on the map to see what's in it, then tick what should go. Right-click a sector to mark it for deletion. Drag to move the map and scroll to zoom.
4. Choose **Save a trimmed copy**. The copy appears next to the original with `_trimmed` in its name, ready to load in the game.

Your original save is only ever read, never changed.

| On the map | Meaning |
| --- | --- |
| Green | Visited, kept as it is |
| Yellow | Visited, will be cleaned |
| Red with a cross | Will be deleted |
| Gray | Not visited, takes no space |
| White ring | Where you are now |

| You can clean out | What it covers |
| --- | --- |
| Loose items | Everything floating in space, valuable or not |
| Ship scraps | Wreck pieces with fewer than 20 parts |
| Bigger wrecks | Wrecks with 20 parts or more |
| Asteroid pieces | Broken-off pieces under 100 tiles; the smallest whole asteroids have 100 |

## Good to know

- **Deleted sectors come back different.** If you return to one, the game builds it again as if you had never been there, with a new layout.
- **Resources go with the debris.** Loose items and whatever is still inside a wreck are gone in the copy. Collect or salvage what you want first.
- **Some things are always kept:** the current sector, sectors with your ships or crew or an active mission, wrecks with crew in them, and any debris the rest of the save still refers to.
- **Ships from mods:** wrecks of ship types that a mod added are left alone.
- **It can fix a crash.** The game builds sectors from a seed. If a sector was deleted from a save without changing its seed, going back there can crash the game once you have crew from it. Deleted sectors get a new seed here, and so do sectors that another tool removed earlier.
- **Large saves need memory:** about 1 GB for a 7 MB save.

## Build

Install the .NET 10 SDK and run `build.bat`. The app ends up in `dist`. GitHub builds and publishes the releases by itself when a version tag is pushed. It targets .NET Framework 4.8, which Windows already includes; the SDK is only needed to build it.

This is an unofficial project and isn't affiliated with Walternate Realities.
