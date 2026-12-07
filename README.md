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

| Shovel | Price | What it's good at |
| --- | --- | --- |
| Trusty Plastic | starter | Light and forgiving all-rounder |
| Wide Pusher | $60 | Very wide, pushes big piles; small scoop, short throws |
| Deep Scoop | $90 | Carries nearly twice as much per throw |
| Steel-Edged Classic | $140 | Scrapes cleaner, winds up fast, throws furthest |
| Sleigh Shovel | $240 | Huge scoop and push for moving mountains; heavy, short throws |

| Upgrade | Levels | Effect |
| --- | --- | --- |
| Work Gloves | $25 / $50 / $90 | Throws go 8% further and wind up 10% faster per level |
| Blade Wax | $30 / $60 | Pushing slows you less and sheds less snow off the ends |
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

- **Deformable snow.** The yard is a 10 cm heightfield of snow, rendered as chunked meshes
  that rebuild only where you dig. Cut edges stay crisp.
- **A real shovel.** The shovel you see is the one that touches the snow, and it only touches
  the snow while you hold the shovel button. Snow only reacts where
  the underside of the scoop actually passes through it. Hold the button to lower the shovel, then
  look down at your work (about 35° or more) to set the blade on the ground. Look a little higher to
  skim just the top layer, or look ahead to lift it clear. The blade rests on the pavement and lawn
  instead of sinking into them.
- **Snow goes in over the front edge.** Only snow the blade drives into with its open front
  ends up in the scoop. Press the blade down onto snow and it squeezes out to the sides. Bump
  snow with a side wall or the back of the scoop and it gets shoved along instead.
- **Solid things stay solid.** Snow never ends up inside the house, fences, trees, posts or
  the snowman. Pushed and thrown snow piles up against them, and the shovel slides back toward
  you rather than passing through them.
- **Scrape and push.** Walk with the blade down. The shovel fills up first.
  After that, the extra snow builds into a soft ridge in front of the blade. The ridge is part of
  the snow surface, so it blends in. It sheds snow off both sides as you walk, and when you let go
  it stays where it is and settles.
  Pushed up against a wall, post or trunk, the pile packs up only as high as snow will stand and
  the rest squeezes out around the ends of the blade.
- **Throw.** Hold the throw button to wind up: a tap flicks snow just aside, a full wind-up
  flings it across the yard. You plant your feet while winding up; steer left or right to throw
  over that shoulder.
  With snow in the scoop, a faint dotted arc and a ring show where it will land. Thrown snow
  lands as a soft mound, and loose snow settles to a natural angle of repose.
- **Working blade.** While the shovel button is held, your arms set the blade down on the
  ground and keep it at a shallow angle, so its front edge catches even thin leftover scraps.
- **A heavy shovel feels heavy.** Deep drifts and a full blade slow you down a little.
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
`--title`, `--money=<n>` (start with n tips), `--shovel=<id>` (buy and use pusher, deep, steel or sleigh), `--catalog` (open the catalog), `--debugmenu` (open the debug menu), `--padmenu` (drive the debug menu with a simulated controller), `--pad` (simulated gamepad input), `--throw` (with `--pad`: wind up and throw to the right), `--charge=<0..1>` / `--side=<-1..1>` (hold a wind-up to show the aiming arc), `--scraps` (thin leftover bits on a cleared driveway), `--backoff` (with `--pad`: push into the garage, step back, empty the scoop, scrape the door again, step back and print how much snow is left at the wall), `--release` (let go of RT at the end), `--turn=<x>` (right-stick turn during `--pad`), `--screenshot=<png>` and `--frames=<n>`.

## Branches

New features are developed on the `preview` branch.
