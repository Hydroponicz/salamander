# Snow Day

A cozy, first-person snow shoveling game made with **Godot 4.7.2 (.NET / C#)**.

It's early morning and snow fell overnight. Clear the driveway, the front walk and the
sidewalk, and toss the snow onto the lawn. Take your time.

![Screenshot](docs/screenshot.png)

## Controls

| Action | Input |
| --- | --- |
| Walk | WASD / arrow keys |
| Look | Mouse |
| Scrape (lower the blade) | Hold left mouse |
| Toss the load | Right mouse, Space or E |
| Music on/off | M |
| New snowfall | N |
| Pause | Esc (click to resume) |

## How it plays

- **Deformable snow.** The yard is a 10 cm heightfield of snow, rendered as chunked meshes
  that rebuild only where you dig. Cut edges stay crisp.
- **Scrape and push.** Hold the mouse to lower the blade and walk. The shovel fills up first.
  After that it pushes a berm of snow ahead of you, which slumps to the sides as you go.
- **Toss.** Thrown snow flies in an arc and lands as a soft mound. Loose snow settles to a
  natural angle of repose.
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
scripts/SnowClump.cs     Thrown snow projectiles
scripts/WorldBuilder.cs  House, neighbours, trees, fences, props
scripts/Effects.cs       Snowfall, chimney smoke, powder puffs
scripts/Ambience.cs      Procedural audio
scripts/Hud.cs           Minimal UI
scripts/DebugTools.cs    Command-line helpers for screenshots/testing
```

### Debug helpers

Arguments after `--` are read by `DebugTools.cs`:

```bash
godot --path . -- --demo --pose=-1,0,9.5,0.35,-0.45 --screenshot=shot.png --frames=200
```

`--pose=x,y,z,yaw,pitch`, `--demo` (shovels part of the driveway), `--scrape`, `--toss`,
`--title`, `--screenshot=<png>` and `--frames=<n>`.

## Branches

New features are developed on the `preview` branch.
