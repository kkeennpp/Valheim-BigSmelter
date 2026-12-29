# Changelog

## 1.10.2
- **Shift to add everything:** hold Shift while using the ore, wood or coal slot to put in everything that fits in one press. Mixed ore goes in grouped by type. Items keep the game's cheat mark.
- **Stacked output:** the Big Smelter and Big Charcoal Kiln keep finished bars and Big Coal inside and drop them as full stacks, like the windmill. A stack also drops when the ore type changes.
- **Auto-dump:** whatever is finished drops automatically when the queue runs out.
- **Early collection:** click the output spot to drop what's finished so far. On the Big Charcoal Kiln, it's just above the wood port.
- The Big Charcoal Kiln now counts Big Coal, not wood, when it builds a stack, so Big Coal comes out in full stacks.
- Recipes lowered to **40 Grausten**: the Big Smelter costs 40 Grausten, 2 Molten Core and 5 Flametal, and the Big Charcoal Kiln costs 40 Grausten and 2 Molten Core. Existing config files keep their old recipe until you edit or delete them.
- New config sections: `[Bulk Add]` (Enabled, VanillaPieces) and `[Output]` (StackOutput, AutoDump).
- Each game hook is now applied on its own, so if a future game update breaks one, only that feature turns off and the log says which.
- Everyone on a server, the server included, needs this version.

## 1.9.1
- Updated the website link to the renamed GitHub repo.

## 1.9.0
- First release.
- **Big Smelter:** built on the blast furnace look with dark Grausten-style stone and a brighter, more orange fire. Smelts what the vanilla smelter does, queues 100 ore, runs twice as fast and burns 1 Big Coal per bar.
- **Big Charcoal Kiln:** as wide as the vanilla kiln and 1.5x as tall, with the same dark stone. Queues 100 wood, runs twice as fast and turns 2 wood into 1 Big Coal.
- **Big Coal:** a 1.5x-size coal chunk made only by the Big Charcoal Kiln, and the Big Smelter's fuel.
- Size, height, queue sizes, speed, fuel, recipes, stone color and fire are all configurable.
