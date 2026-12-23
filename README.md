# Dawn of War IV Mods

Free, open-source mods for Warhammer 40,000: Dawn of War IV, built as BepInEx 6 (IL2CPP) plugins.

The long goal is a siege campaign on Armageddon in which a small group of named squads has to be kept alive.
It is being built as a set of small mods that each work on their own:

- name your squads and characters
- a roster that carries over between battles
- perks, traits and injuries for each character
- Orks that grow when they survive
- small-squad missions with no base
- faction packs
- Armageddon maps
- the campaign that ties them together

Nothing here is released yet. Each mod gets its own folder under `src/` and its own Nexus Mods page when it is
ready.

## Building

You need the .NET SDK 8 or later and a copy of the game with the BepInEx pack for Dawn of War IV installed and
launched once (that first launch generates the assemblies the plugins compile against).

1. Copy `local.props.example` to `local.props` and set `Dow4Dir` to your game folder, the one that holds the
   `DawnOfWar4` and `Addressables` folders. `local.props` is ignored by git.
2. `dotnet build -c Release`

Each plugin builds to `src/<Plugin>/bin/Release/net6.0/`. To install one, copy its `.dll` into
`<Dow4Dir>/DawnOfWar4/BepInEx/plugins/<Plugin>/`.

## What is not in this repository

- No game code and no game art. The plugins reference the game's assemblies on your own disk.
- No other author's mod. A mod we depend on is named with its Nexus Mods number, never copied in.
- No personal data: no real names, email addresses, user folder paths, machine names or player names, in
  files, screenshots or commit metadata.

## Disclosure

These mods are written with AI assistance and say so on their Nexus Mods pages.

## Disclaimer

Unofficial fan work. Not affiliated with or endorsed by Games Workshop, Deep Silver or KING Art Games.
Warhammer 40,000 and Dawn of War are trademarks of their owners.

## Helsreach campaign (work in progress)

`Dow4Mods.Helsreach` adds a Helsreach entry to Campaign > New Campaign. Start Campaign begins a first cut:
two of the game's own hive-city battles, in order. Its saves carry its own name and never replace another campaign's.

Two other authors' mods are used when they are installed, and nothing changes without them: the Titans of God
Machines (Nexus Mods, Dawn of War IV mod 63) walk with the allied line in three chapters, and the Guard squads of
Astra Militarum (github.com/NVG-Games/dow4-astra-militarum, switched on in its own config) stand as a second rank
behind the line in the Guard chapters. `[Campaign] GodMachines` and `[Campaign] AstraMilitarum` switch each off.

The entry can show a film of your own: put an H.264 `.mp4` named `helsreach_preview.mp4` in the plugin's folder
(`BepInEx/plugins/Dow4Mods.Helsreach`). No film is included here. Credit the one you add with `[Video] Credit` in the
plugin's config file; the credit shows under the entry's description.
