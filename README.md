# White Christmas - Snow, Gifts and Snowball Fights for Schedule I

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/whitechristmas](https://support.doodesch.de/whitechristmas).

> Hyland Point under real snow, with a huge tree in the town centre and people who throw back.

![Version](https://img.shields.io/badge/version-1.0.0-blue)
![Game](https://img.shields.io/badge/game-Schedule%20I-purple)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3+-green)
[![Discord](https://mods.doodesch.de/img/badge.svg)](https://mods.doodesch.de)

## Snow

- Deep snow on streets, roofs, cars, trees, bushes and props. Shoes, tyres and loose objects press tracks into it.
- It stays dry under bridges and roofs, and it melts around fires.
- Drive, and the snow blows off your car in patches.
- The sea, the canal and the ponds are frozen. You can walk on them.
- Mornings stay dark longer and evenings start earlier.

## Snowballs

- Scoop up snow and it goes into your hotbar, ten balls to a slot.
- Throw one at somebody. Some laugh, some throw back, some run. It does no damage and gives no wanted level.
- You can also sniff it. Leave the yellow snow alone. Or don't.

## Christmas

- A huge tree stands in the town centre. Your customers and dealers leave gifts under it overnight.
- Put a packaged product under the tree and it becomes a gift too.
- Some gifts hold a letter. Hang it on a wall you own.
- Three small winter quests, fairy lights, santa hats, breath in the cold, sleigh bells.

## Controls

| Input | Action |
|---|---|
| G | Pick up snow, hold for more |
| Left mouse | Hold to wind up, let go to throw |
| Right mouse | Sniff the ball in your hand |

You need a free hotbar slot for snow and for letters.

## Settings

Winter runs from December 1 to January 6. In `UserData/MelonPreferences.cfg`, section `WhiteChristmas`:

| Setting | Default | What it does |
|---|---|---|
| `Winter` | `Auto` | `On` is winter all year, `Off` is never |
| `SnowDepth` | `1` | `0.5` is half as deep, `2` is the most |
| `Snowfall` | `1` | Share of the falling flakes, `0` to `1` |
| `SnowballKey` | `G` | Key to pick up snow |
| `SantaHats` | `true` | Hats on townspeople and players |
| `Music` | `true` | Sleigh bells, the carol and the hour chime |

## Requirements

- [MelonLoader](https://melonwiki.xyz/) 0.7.3 or newer
- [S1API](https://www.nexusmods.com/schedule1/mods/1634) 3.2.5 or newer

## Installation

1. Install MelonLoader and S1API.
2. Install White Christmas with your mod manager, or put `WhiteChristmas.dll` into the game's `Mods` folder.
3. In co-op, every player needs the same version.

Text in English, German, Spanish, French, Italian, Japanese, Portuguese and Chinese.

## For developers

- `Snow/` paints the height map and the snow on models, `Snowballs/` holds the hands, balls and items, `Tree/` and `Gifts/` the tree and what lies under it, `Festive/` the lights, hats and sounds.
- `unity/` builds the shaders and particles into the embedded bundle (`unity/build.ps1`).
- The Debug build adds the console command `wc help`. `tests/` holds checks that run against a started game.
