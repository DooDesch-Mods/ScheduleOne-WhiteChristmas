# Changelog

All notable changes to White Christmas are documented here. Format based on [Keep a Changelog](https://keepachangelog.com).

## [1.5.3] - 2026-12-31

### Changed

- Steps in the snow are half as loud now, yours and those of others. `StepVolume` still turns them down further.

### Fixed

- Motel roofs no longer stay bare when a unit shows up only after the save has loaded. Thanks to ESTONlA for both changes!

## [1.5.2] - 2026-12-29

### Fixed

- A stutter every few seconds on large saves is gone. It came from searching the town for rooms.

## [1.5.1] - 2026-12-29

### Fixed

- Single flakes no longer get into the motel back room that Based builds.
- The storm's snow streams are now kept off floors inside rooms.
- While you are below the ground, snowfall and storm haze are now switched off around you.

## [1.5.0] - 2026-12-29

### Added

- I let the manholes give off a light steam in winter, a sign that it is warmer down there.

## [1.4.13] - 2026-12-29

### Changed

- I made the storm blow in under bridges only from the side the wind comes from, with no hard edge.
- Opening or shutting a manhole now pushes the snow aside, like a footprint.

### Fixed

- I keep snow and flakes out of rooms now, including rooms you build with Based while you play.
- No more flakes falling down shut manhole shafts.
- The thawed patch sits on the manhole lid instead of beside it.
- I removed the black stripe under the overpass and the two lines of snow on the road below it.
- Canopies no longer catch the storm.

## [1.4.11] - 2026-12-29

### Fixed

- The deck of the West bridge gets deep snow and footprints again, not just a thin layer.
- Storm snow no longer blows into rooms built with Based, such as the motel annex.

## [1.4.10] - 2026-12-29

### Fixed

- Snow no longer falls into rooms on a raised floor, such as the motel room, during a snowstorm.

## [1.4.9] - 2026-12-29

### Fixed

- You can pick up snow again after the intro of a new game, and fireworks and Santa's bell work there too.
- Snowballs and Santa's bell work again after you go back to the menu and load a save.

## [1.4.8] - 2026-12-29

### Added

- Rain is now a snowstorm: I added driven flakes, gusts, a bright haze that hides houses and a howling wind.
- The storm is weaker in light rain, moves in with the weather and glows around street lamps.
- Storm snow blows a little way in under bridges and canopies.
- The storm brings its own haze, also with winter fog turned off.

### Fixed

- Snow no longer blows past windows and doors into rooms like the Taco Ticklers dining room.
- No more snow lying over places where the ground is dug away.
- I changed how snow leaves with a moved or rebuilt RV, so it should no longer hang at the old spot.

## [1.4.7] - 2026-12-28

### Fixed

- Your own breath comes from your mouth, and people no longer walk through theirs.
- Rain can no longer be heard while it snows, indoors and in vehicles too.

## [1.4.6] - 2026-12-28

### Fixed

- Snow no longer covers the furniture inside the drivable RV from RV Repair Van.

## [1.4.5] - 2026-12-28

### Fixed

- Fir trees nearby carry snow again on Schedule I 0.4.9f5 instead of turning dark grey.
- Snow no longer covers the floor of sunrooms and other rooms with a glass roof. Thin strips can still show there.
- Snow can no longer be picked up during the opening of a new game.

## [1.4.4] - 2026-12-28

### Fixed

- Storage racks can display Santa's Bell, fireworks and snowballs when you drag or quick-move items. Thanks to madjagstudios for the report.
- Joining a winter game no longer causes repeated errors as the Christmas tree's interaction prompts load. Thanks to madjagstudios for reporting this.
- Forest snow on Schedule I 0.4.9f5 now uses the game's own tree lighting and shadows.

## [1.4.3] - 2026-12-25

### Fixed

- The note at the burnt camper can be read on 0.4.8.
- Wish letters are there again after loading a second game.

### Changed

- S1API: 3.3.0 on game 0.4.8, 3.2.5 or newer on 0.4.7.

## [1.4.2] - 2026-12-25

### Fixed

- Both hardware stores sell fireworks in every game language on 0.4.8.
- Cars leave tyre tracks in the snow on 0.4.8f10.
- The winter quests work on 0.4.8.

### Changed

- Needs S1API 3.3.0 or newer.

## [1.4.1] - 2026-12-25

### Fixed

- The camper in the intro drive leaves tyre tracks in the snow.

## [1.4.0] - 2026-12-24

### Added

- Snowballs you throw into the snow stay there. Kick one along and it grows, then your hands start pushing it.
- There is no largest size. The snow you roll up is gone until it snows over again.
- Roll one ball close to another and the smaller one jumps on top. The third one makes a snowman, with one of six hats.
- Break balls and snowmen with fists, weapons, explosions or a car. A large ball knocks people over, and nobody gets hurt.
- Snowmen and large balls stay in your save. `RollingSnowballs` turns all of this off.

## [1.3.0] - 2026-12-24

### Added

- The Komodo 3000 is worth its $3,000 now: a flash, then a trip. People near it get strange eyes for two in-game days.
- Only want the snow? Set `Christmas` to `false`: no tree, gifts, fairy lights, Santa, hats or music.
- `WinterFog` puts fog over the town, sometimes thick and sometimes thin. It is off by default.
- `StepVolume` turns the steps in the snow down, `0` is off. Steps of other people are quieter by default, too.
- Fireworks show on the ground where they will stand before you light them.

### Changed

- All fireworks look and sound bigger, from the rocket to the crate with 100 shots.
- Snow on the ground needs about a third of the graphics power it needed before, most of all in high resolutions.
- Santa flies lower and closer, so you can hit him. He also got a proper ho ho ho.
- You can see your own breath and that of others much better, at night too.
- Fireworks get quieter the further away they are.

### Fixed

- The sparkler burns down now, does not repeat its sound all the time and shows in third person.
- The parking garage has no strips of snow on its ramp any more, and you can drive through.
- Lighting a firework no longer freezes the game for a moment.
- If the game loses the snowball item, picking up snow no longer claims that your inventory is full.

## [1.2.1] - 2026-12-23

### Added

- Want fireworks in July? Set `FireworkShop` to `Always` and the hardware stores sell them all year, no snow needed.
- `Never` keeps them off the shelves. `Season` is the default and works as before.

## [1.2.0] - 2026-12-23

### Added

- Dan and Handy Hank sell 13 fireworks all winter, from a $10 sparkler to a 100-shot crate and the $3,000 Komodo 3000.
- Take one in your hand, click, and stand back. People look up at the pretty ones and run from the loud ones.
- Nobody gets hurt and nobody calls the police.
- Whoever sees the Komodo 3000 stumbles about and wears dark glasses for two in-game days.
- Too bright for you? Turn off `BrightFlashes` and the white screen becomes a faint flash.

### Changed

- Santa, his reindeer and his sleigh look completely new. Santa has a belly now, and he leaves a trail of glitter.

### Fixed

- Snowballs, fireworks, the bell and letters can no longer be picked as storage filters. With such a filter, the
  storage did not open any more once the mod was removed.
- The parachutes of the presents are no longer drawn inside out.

## [1.1.1] - 2026-12-23

### Fixed

- Less stutter in winter: the snow on cars, trees and props costs less, above all while you stand still.
- Mods that keep building no longer cause a stutter on every change. The snow catches up every 10 seconds at most.

## [1.1.0] - 2026-12-23

### Added

- Santa flies over the town every in-game night at 22:00 from December 24 to 26 and drops presents. The date is the
  one on your PC.
- Hit him with snowballs and he throws coal back. Eight hits tear his sack open.
- A golden gift lies under the tree every in-game day. Ring the bell inside it outdoors and Santa comes right away.
- Rockets, fountains and batteries come out of his presents. A big show with a countdown starts when the year ends on
  your PC.
- Switch either one off with `Santa` and `Fireworks`. And do not press the button behind the town hall.

### Fixed

- People who enjoy your snowball now smile. Before, their face stayed the same and the log filled with errors.
- Game 0.4.8 beta: speech bubbles, the names on gifts and the police quest no longer need Polyfill.

## [1.0.3] - 2026-12-23

### Fixed

- Game 0.4.8 beta: gifts, letters and the gift spot under the tree show their prompt again.

## [1.0.2] - 2026-12-23

### Fixed

- Bins, crates and post boxes shake off their snow when you knock them over. The snow used to stay on them.
- No more snow inside the RV in a new game or in the back room of the laundromat. Thanks to B.A. and mikołek for the
  reports!
- Snow edges stopped flickering, for example on the phone booths.
- With Based, snow no longer hangs in the air while the bungalow gets its second floor, and the new roof snows in.
- The bows on the gifts are complete again.

## [1.0.1] - 2026-12-22

### Added

- Settings to switch off the Christmas tree, gifts, fairy lights, quests, ice, short days and yellow snow, each on
  its own. Add `Winter = On` for snow all year without Christmas.
- Gifts from people of the Discord carry a small Discord sticker.
- Skateboards and scooters leave grooves in the snow instead of footprints. Thanks to cptfruehkoelsch for the report!

### Changed

- Steps in the snow sound soft and crunchy.
- Snow flies off a driving car bit by bit. Half of it used to vanish at once.

### Fixed

- The police step of "Snowball Fight" works: hit an officer three times, then get 25 m away. The quest shows both.
- Serena Flats had no snow. The town, the ranch and the hills are covered now.
- Footprints stay visible on clear days, and they also show on stairs. The snow used to turn plain white in full sun.
- The snow on cars and their windows no longer slides around while you drive.
- The overpass ramp, the burnt-out RV and some flat roofs were bare, and a dark line ran along the overpass.

## [1.0.0] - 2026-12-22

### Added

- Snow on streets, roofs, cars, trees and props. Shoes, tyres and loose objects press tracks into it, and it blows
  off your car while you drive.
- Snowballs: pick up snow with `G`, throw it at people, and some of them throw back. Or sniff it.
- A huge tree in the town centre with gifts from your customers, your dealers and the Discord. Your own packaged
  product turns into a gift there too.
- Frozen sea, canal and ponds you can walk on, longer nights, fairy lights, santa hats and sleigh bells.
- Three winter quests. Winter runs from December 1 to January 6, or all year with `Winter = On`.
