# Big Smelter

A faster late-game way to process early metals. Adds two pieces to the hammer's Crafting tab, plus a new fuel.

**Big Smelter**
- built on the blast furnace's look at 1.25x the size, with dark Grausten-style stone and a brighter, more orange fire
- smelts what the vanilla smelter does (copper, tin, iron, silver, scrap, etc.)
- queues up to 100 ore (vanilla: 10)
- burns **1 Big Coal per bar** and makes a bar every 15 seconds (vanilla: 2 coal per bar, 30 seconds)
- holds 100 Big Coal, enough for a full ore queue
- costs 40 Grausten, 2 Molten Core and 5 Flametal

**Big Charcoal Kiln**
- as wide as the vanilla kiln but 1.5x as tall, with the same dark Grausten-style stone and a brighter, more orange fire
- queues up to 100 wood (vanilla: 25)
- turns 2 wood into 1 **Big Coal**, one every 15 seconds, which keeps one Big Smelter running
- takes the same wood types as the vanilla kiln
- costs 40 Grausten and 2 Molten Core

**Big Coal**
- a coal chunk 1.5x the size of normal coal
- only the Big Kiln makes it, and only the Big Smelter burns it
- normal coal doesn't work in the Big Smelter, so keep a vanilla kiln if you need regular coal

Turn off `[Big Coal] Enabled` to go back to normal coal for both.

**Shift to add everything**
- Hold **Shift** while using the ore, wood or coal slot to put in everything that fits in one go, grouped by type, so mixed ore goes in one kind at a time.
- Works on the Big pieces; turn on `[Bulk Add] VanillaPieces` to use it on vanilla smelters and kilns too.

**Stacked output**
- The Big pieces keep finished bars (or Big Coal) inside and drop them as full stacks, like the windmill.
- Whatever is finished drops automatically when the queue runs out.
- Click the output spot to drop what's finished early. On the Big Charcoal Kiln, the collect spot is just above the wood port, so aim slightly higher than the port; the hover text shows which one you're pointing at.

## Config

`BepInEx/config/madtongpu.bigsmelter.cfg`

| Section | Key | Default | Notes |
|---|---|---|---|
| Big Coal | Enabled | true | false = both pieces use normal coal |
| Big Coal | Scale | 1.5 | Size compared to normal coal |
| Smelter | Enabled | true | |
| Smelter | Scale | 1.25 | Width and depth compared to the vanilla blast furnace |
| Smelter | Height | 1.25 | Height compared to the vanilla blast furnace |
| Smelter | MaxOre | 100 | Ore queue size |
| Smelter | MaxFuel | 0 | 0 = enough fuel for a full ore queue |
| Smelter | FuelPerBar | 1 | Big Coal per bar |
| Smelter | SpeedMultiplier | 2 | 2 = twice as fast |
| Smelter | Recipe | Grausten:40,MoltenCore:2,FlametalNew:5 | ItemID:amount, comma separated |
| Smelter Looks | StoneColor | #5A524E | Stone tint color |
| Smelter Looks | StoneColorAmount | 0.7 | 0 = vanilla stone, 1 = full StoneColor |
| Smelter Looks | FireBrightness | 1.8 | Fire light multiplier |
| Smelter Looks | FireColor | #FF7A1A | Color the fire is tinted toward |
| Smelter Looks | FireColorAmount | 0.7 | 0 = vanilla color, 1 = exactly FireColor |
| Kiln | Enabled | true | |
| Kiln | Scale | 1 | Width and depth compared to the vanilla kiln |
| Kiln | Height | 1.5 | Height compared to the vanilla kiln |
| Kiln | MaxWood | 100 | Wood queue size |
| Kiln | WoodPerBigCoal | 2 | Wood needed for each Big Coal |
| Kiln | SpeedMultiplier | 2 | 2 = twice as fast |
| Kiln | Recipe | Grausten:40,MoltenCore:2 | ItemID:amount, comma separated |
| Kiln Looks | StoneColor | #5A524E | Stone tint color |
| Kiln Looks | StoneColorAmount | 0.7 | 0 = vanilla stone, 1 = full StoneColor |
| Kiln Looks | FireBrightness | 1.25 | Fire light multiplier |
| Kiln Looks | FireColor | #FF7A1A | Color the fire is tinted toward |
| Kiln Looks | FireColorAmount | 0.4 | 0 = vanilla color, 1 = exactly FireColor |

| Bulk Add | Enabled | true | Shift + use adds everything that fits |
| Bulk Add | VanillaPieces | false | Also allow it on vanilla pieces |
| Output | StackOutput | true | Big pieces drop output as full stacks |
| Output | AutoDump | true | Drop what's finished when the queue runs out |

Restart the game after changing the config.

## Multiplayer

Everyone on the server, including the server itself, needs the mod. Jotunn will stop you from joining if versions don't match.

## Requires

- BepInExPack_Valheim
- Jotunn
