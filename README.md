# Snow Day

A cozy, first-person snow shoveling game made with **Godot 4.7.2 (.NET / C#)**.

It's early morning and snow fell overnight. Clear the driveway, the front walk and the
sidewalk, and toss the snow onto the lawn. Take your time.

![Screenshot](docs/screenshot.png)

## Controls

| Action | Keyboard & mouse | Controller |
| --- | --- | --- |
| Walk | WASD / arrow keys | Left stick |
| Look | Mouse | Right stick |
| Lower the shovel | Hold left mouse | Hold RT (or LB) |
| Throw the load | Hold right mouse, Space or E, then let go | Hold A or RB, then let go |
| Throw to the side | Hold A or D while winding up | Left stick left/right while winding up |
| Music on/off | M | Y |
| Hardware catalog | C or Tab | X |
| New snowfall | N | Back / View |
| Volume down / up | - / + | D-pad down / up |
| Pause / sound settings | Esc | Start |
| Resume | Esc or the button | A on the button, B or Start |

Any Xbox, PlayStation or Switch Pro controller that Godot recognises works; the button names
above use the Xbox layout. On-screen prompts switch automatically to whatever you last
touched. Controllers rumble softly while you scrape and when you toss. The game pauses if the
window loses focus or the controller disconnects.

## Tips, shovels and upgrades

The neighbours tip you $1 for every percent of the job you clear (counted once per snowfall)
and $25 more when it's all done. Spend tips in the **hardware catalog** (C / X, or from the
pause screen). Your tips, shovels and upgrades are saved to `user://save.cfg`.

| Shovel | Price | Holds | What it's good at |
| --- | --- | --- | --- |
| Trusty Plastic | starter | 12 kg | Light and forgiving all-rounder |
| Wide Pusher | $60 | 11 kg | Very wide, clears broad lanes; shallow scoop, short throws |
| Deep Scoop | $90 | 20 kg | Carries over half as much again per throw |
| Steel-Edged Classic | $140 | 17 kg | Scrapes cleaner, winds up fast, throws furthest |
| Sleigh Shovel | $240 | 46 kg | Huge scoop for moving mountains; a full load only gets lobbed a short way |

| Upgrade | Levels | Effect |
| --- | --- | --- |
| Work Gloves | $25 / $50 / $90 | Throws go 8% further and wind up 10% faster per level |
| Blade Wax | $30 / $60 | Pushing a big pile slows you down less |
| Winter Boots | $35 / $70 | Deep snow slows you less; you walk 6% quicker per level |

You can switch between shovels you own at any time from the catalog.

### Debug menu

In debug builds (running from the Godot editor), press **F1** or **click both sticks** on a
controller to open a debug menu. It's one list you can drive with the d-pad (A to use an item,
B to close), with options to:

- add or clear tips
- switch to any shovel, or own them all
- step each upgrade through its levels, or max or remove them all
- fill or empty the scoop
- clear the whole job (to see the completion bonus)
- start a new snowfall

The first time you open it, it switches to a **sandbox save** so testing can't spoil your real
progress. You can turn the sandbox off from the menu to go back to your real save.

The pause screen has **Volume**, **Effects** and **Music** sliders. They are saved to
`user://settings.cfg`, so they stay set between sessions.

## How it plays

- **Snow with real weight.** The yard is a 10 cm grid of snow, rendered as chunked meshes that
  rebuild only where you dig. Every point knows how deep its snow is *and* how much it weighs,
  so snow is never created or destroyed. It only gets moved, pushed, packed or thrown.
  - Fresh snowfall is light and fluffy (about 120 kg/m³). Wind drifts by the house and fences
    are denser, and the plow berm is heavy and chunky.
  - Shovelled, pushed and thrown snow is denser (260–320 kg/m³).
  - Your boots pack the snow underfoot into footprints (330 kg/m³), and you walk on top of
    that packed layer.
  - Packed snow looks a little greyer and smoother.
  - Fresh, undisturbed snow is cohesive, so cut edges stay crisp. Loose snow slumps to a
    steep angle of repose.
- **A real shovel.** The shovel you see is the one that touches the snow, and it only touches
  the snow while you hold the shovel button. Snow only reacts where
  the underside of the scoop actually passes through it. Hold the button to lower the shovel, then
  look down at your work (about 35° or more) to set the blade on the ground. Look a little higher to
  skim just the top layer, or look ahead to lift it clear. The blade rests on the pavement and lawn
  instead of sinking into them.
- **The scoop holds what fits in it.** How much a shovel holds comes from the size of its
  scoop, as a heaped scoopful in kilograms. Snow pressed into a scoop packs a little, so it holds
  over twice its volume in fresh snow. Snow driven in over the front edge, or that the blade is
  set down on, rides into the scoop. Bump snow with a side wall and it's shoved out to the side;
  drag the back of the scoop through it and it's dragged along behind.
- **Solid things stay solid.** Snow never ends up inside the house, fences, trees, posts or
  the snowman. Pushed and thrown snow piles up against them, and the shovel slides back toward
  you rather than passing through them.
- **Scrape and push.** Walk with the blade down. The scoop fills first. After that, the blade
  bulldozes the snow: it piles up in front of the blade and travels with it, getting heavier as
  you go. A big pile slows you down.
  - Once the pile is about as tall as snow will stand, more snow tumbles off the ends of the
    blade into windrows along your lane.
  - Pushed up against a wall, post or trunk, the snow has nowhere to go but out around the ends
    of the blade.
  - Let go and the pile stays where it is and settles.
- **Throw.** Hold the throw button to wind up: a tap flicks snow just aside, a full wind-up
  flings it across the yard. You plant your feet while winding up; steer left or right to throw
  over that shoulder.
  With snow in the scoop, a faint dotted arc and a ring show where it will land. Thrown snow
  lands as a soft mound. A heavier load leaves the blade slower: a few kilos fly, while a
  sleigh-full gets lobbed.
- **Working blade.** While the shovel button is held, your arms set the blade down on the
  ground and keep it at a shallow angle, so its front edge catches even thin leftover scraps.
- **A heavy shovel feels heavy.** Wading through fluffy snow, carrying a full scoop (by its
  weight in kg) and pushing a big pile all slow you down.
- **Procedural audio.** Wind, the scrape of the blade, footstep crunches, landing thumps and a
  gentle music-box melody are all generated in code. There are no audio files.
- The snowplow has left a berm across the end of the driveway, of course.

## Running

1. Install the **.NET 8 SDK** and **Godot 4.7.2 .NET** edition.
2. Open `project.godot` in Godot, press **Build**, then **Run** (F5).

Or from the command line:

```bash
dotnet build
godot --path .
```

## Project layout

```
scenes/Main.tscn         Entry scene (a single node; everything else is built in code)
scripts/Main.cs          Input map, lighting/environment, game loop
scripts/SnowField.cs     Snow heightfield: scraping, depositing, settling, meshing, snow shader
scripts/Player.cs        First-person controller, head bob, footsteps
scripts/Shovel.cs        View-model shovel, scrape and toss logic
scripts/Gear.cs          Shovel and upgrade catalog data
scripts/Progress.cs      Tips, owned shovels and upgrades (saved)
scripts/Catalog.cs       The hardware catalog screen
scripts/SnowClump.cs     Thrown snow projectiles
scripts/WorldBuilder.cs  House, neighbours, trees, fences, props
scripts/Effects.cs       Snowfall, chimney smoke, powder puffs
scripts/Ambience.cs      Procedural audio
scripts/Hud.cs           Minimal UI (prompts adapt to keyboard or controller)
scripts/Settings.cs      Saved volume settings
scripts/Layers.cs        Physics layer bits (props, yard bounds, ground, player)
scripts/GameState.cs     Playing/paused state and the active input device
scripts/DebugTools.cs    Command-line helpers for screenshots/testing
```

### Debug helpers

Arguments after `--` are read by `DebugTools.cs` (test runs use a separate `user://debug_save.cfg`):

```bash
godot --path . -- --demo --pose=-1,0,9.5,0.35,-0.45 --screenshot=shot.png --frames=200
```

`--pose=x,y,z,yaw,pitch`, `--demo` (shovels part of the driveway), `--scrape`, `--toss`,
`--title`, `--money=<n>` (start with n tips), `--shovel=<id>` (buy and use pusher, deep, steel or sleigh), `--catalog` (open the catalog), `--debugmenu` (open the debug menu), `--padmenu` (drive the debug menu with a simulated controller), `--pad` (simulated gamepad input), `--throw` (with `--pad`: wind up and throw to the right), `--charge=<0..1>` / `--side=<-1..1>` (hold a wind-up to show the aiming arc), `--scraps` (thin leftover bits on a cleared driveway), `--backoff` (with `--pad`: push into the garage, step back, empty the scoop, scrape the door again, step back and print how much snow is left at the wall), `--release` (let go of RT at the end), `--lookback` (with `--pad`: let go and turn around before the screenshot, printing the lane's depth profile), `--turn=<x>` (right-stick turn during `--pad`), `--screenshot=<png>` and `--frames=<n>`.

## Branches

New features are developed on the `preview` branch.
