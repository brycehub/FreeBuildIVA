# FreeBuildIVA

Build the inside of your ships in Kerbal Space Program.

- **A VAB for interiors.** Place, move, turn and remove seats, furniture, floors, walls, ladders and flags in any cabin, in the hangar or in flight.
- **Cabins that join up.** Take out the door between two connected parts. Between Mk2 or Mk3 cabins the whole wall can go too, and the floor, walls and ceiling carry straight on into the next one.
- **Walk through it.** It's built on [FreeIva](https://github.com/FirstPersonKSP/FreeIva), so you can get out of your seat and use everything you built.

![The wall between a Mk2 cockpit and its crew cabin, taken out](docs/no-wall.jpg)

| | |
|---|---|
| ![Placing cargo bags on both sides of the mirror line](docs/building.jpg) | ![Working equipment in a Mk3 cabin](docs/equipment.jpg) |

## Dependencies

FreeBuildIVA doesn't work without these. They aren't in the download, so get them first:

| Mod | Tested with | |
|---|---|---|
| **FreeIva** | 0.2.20.2 | [Download](https://github.com/FirstPersonKSP/FreeIva/releases) |
| **Harmony 2** | 2.2.1.0 | [Download](https://github.com/KSPModdingLibs/HarmonyKSP/releases) |
| **ModuleManager** | 4.4.1 | [Download](https://github.com/sarbian/ModuleManager/releases) |

With [CKAN](https://github.com/KSP-CKAN/CKAN), install FreeIva and Harmony 2. ModuleManager comes along by itself.

Not needed, but FreeBuildIVA does more with them:

- [Near Future Props](https://github.com/post-kerbin-mining-corporation/NearFutureProps) and [HabTechProps](https://github.com/benjee10/HabTechProps): many more seats, racks and other things to place. The labs, gardens and fish tanks need Near Future Props, and the workshop desks look a lot better with it.
- [Station Parts Expansion Redux](https://github.com/post-kerbin-mining-corporation/StationPartsExpansionRedux) with its interiors: centrifuges to furnish, and the fish for the fish tanks
- [USI Life Support](https://github.com/UmbraSpaceIndustries/USI-LS): the gardens and fish tanks make food
- [DeepFreeze](https://github.com/linuxgurugamer/DeepFreeze): freezers for the crew, and the Compact Cryopod
- [MKS](https://github.com/UmbraSpaceIndustries/MKS) or [Extraplanetary Launchpads](https://github.com/taniwha/Extraplanetary-Launchpads): the materials to build equipment in flight. The workshop desks need Launchpads.
- [OPT Spaceplane](https://github.com/StoneBlue/OPT_Streamlined): the working elevator and storage room (tested with 3.1.1)
- [HUDReplacer](https://github.com/KSPModStewards/HUDReplacer) with [ZTheme](https://github.com/zapSNH/ZTheme): the builder follows the theme

## Install

You need KSP 1.12 and the dependencies above.

1. Download the zip from [Releases](../../releases).
2. Put the `FreeBuildIVA` folder from its `GameData` into your game's `GameData`.

## Opening the builder

- **In the VAB or SPH:** right-click a part with a cabin, then "Edit interior".
- **In flight, from outside:** the same. With crew aboard, one of them gets up and does the building.
- **In flight, walking around inside:** press B.

You move around like in FreeIva: right mouse to look, WASD to walk, F for doors. Alt+G turns gravity off so you can fly. The "?" at the bottom left shows the controls.

## Building

| | |
|---|---|
| Click in the list, click in the cabin | put something there |
| Click something in the cabin | pick it up |
| Alt+click | copy it, or put it down and keep one in hand |
| Mouse wheel, Alt+wheel | turn it, raise or lower it |
| R, T | tip it over, tip it sideways |
| Delete | remove it |
| 1, 2, 3 | place, move with arrows, rotate with rings |
| N, M, L | snap, mirror, work lamp |
| Ctrl+Z, Ctrl+Y | undo, redo |
| Esc | cancel, or finish |

**Doors, walls and exits** stay until you take them out, in the Doorways box on the right:
- To another cabin: door or no door, and no wall between the stock Mk2 cabins and between the stock Mk3 ones. In `Settings.cfg` you can add other parts, or allow it everywhere with `wallRemoval = true` (experimental: some pairs of cabins get ragged edges, gaps or a step in the floor). A doorway has one door, and you pick which way it opens.
- Adapters, decouplers and fuel tanks between two cabins work too. FreeIva starts most fuel tanks as Blocked: right-click them in the hangar and set FreeIva to Passable first.
- The flexible ports of [Flexible Docking](https://github.com/DMagic1/KSP_Flexible_Docking) have a tunnel inside that bends along with them.
- To the outside: exit or no exit. The hatch goes and the wall closes up.

**The parts list fills itself** from whatever mods you have: props, the furniture of every cabin, small ship parts and all flags.

**Equipment** (the tab with the funds sign) really works: batteries, fuel cells, tanks, life support, freezers and more. Each one is the real part, so it has its cost and weight. Right-click it while you're inside to open its menu; the mouse is free until you close it. Anywhere else a right click grabs the mouse to look around, and the next one frees it. Tab does that too, whatever you point at. Get in and out of a freezer with Y, like a seat. In flight it has to be built by an engineer, from MaterialKits and SpecializedParts (with MKS) or RocketParts (with Extraplanetary Launchpads).

**Lights** shine where you put them, also under a dome: the lamps in the Lights tab, and the ship's own spotlights and strip lights next to them. U switches them all on and off while you walk around; right-click one for its own switch, its colour and blinking. They use a little power.

**For testing**, two buttons on the right while you build in flight: Instabuild makes everything free and finishes it at once, Bankroll only makes the materials free. Don't want to be tempted? Take them away in the game's Difficulty Options, FreeBuild tab. That's for each save.

**Gardens, fish tanks, labs and workshops** come in two kinds. Some stand on the floor, also under the domes of Station Parts. The Garden Bed goes on anything, also outside: look under Utility in the VAB. Put a few in a row for a farm. The Wall ones are closed boxes and racks for 0 G and for low cabins like those of spaceplanes: they hang on any side of the cabin.

**Workshop desks** are for Extraplanetary Launchpads. One kerbal of the cabin works at each desk, and all launch pads and docks of the ship or base build faster, like with a big workshop. Engineers are the best at it. Who's at work is in the desk's menu. There you also start making what the pads build from: RocketParts out of Metal. With MKS that's MaterialKits (out of Metals, Chemicals and Polymers) and SpecializedParts (out of Silicon and RefinedExotics).

**Centrifuges** have two cabins: the ring that spins, and the core in the middle that stands still. In the ring, up is wherever the axle is, and furniture stands flat on the floor below it. You can build while it spins. People sit in the ring; seats in the core are only for show. In flight, unfold it first.

**OPT Spaceplane extras:** the elevator in the J Mobile Lab works, and the STORAGE hatch in the J-SL Mk III Cockpit opens to a storage room with a lift. Both use F.

Interiors are saved with the craft and with ships in flight. A cabin holds as many crew as it has seats. More options are in `Settings.cfg`.

![The same ship on the runway](docs/in-flight.jpg)

## Good to know

- Made and tested on KSP 1.12.5 with Making History and Breaking Ground.
- Taking out walls works best between parts of the same size. Between very different ones the wall stays, or a small lip is left.
- Centrifuges: tested with the six from [Station Parts Expansion Redux](https://github.com/post-kerbin-mining-corporation/StationPartsExpansionRedux). Walls between the core and the next cabin come out if the two are about the same size.
- Found something broken? [Open an issue](../../issues) with a picture and your `KSP.log`.

## Building it yourself

```bash
KSP="/path/to/Kerbal Space Program" ./build.sh
```

Needs Mono's C# compiler. `Source` joins the cabins, `Source/Builder` is the editor.

## Credits and licence

FreeIva does the hard part of letting kerbals float around inside, by pizzaoverhead, Icecovery and JonnyOThan. Patching uses [Harmony](https://github.com/pardeike/Harmony). Pictures also show parts and props from other mods, which aren't included.

The idea, design and in-game testing are the author's. The code was written by Claude, Anthropic's AI model.

[GPL version 2](LICENSE), the same as FreeIva.
