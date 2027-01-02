# Changelog

## 0.16.0

- Three big gardens for the domes: the Garden Plot, two metres long, for one and a half kerbals; the Curved Garden, which follows the glass of a 5 m dome and fits between two doors; and the Garden Shelves, three layers with lamps over them. They need Near Future Props, like the other gardens, and fit in any cabin that has the room.
- What you put under the glass of a 5 m Station Parts dome can be seen from outside now, on EVA and in the normal view, without anybody in the dome. Lamps under there shine outside as well.
- When you take something out of a cabin or move it, you can walk where it was. In many cabins (all of Benjee's, for example) what you bump into is one invisible shape around the walls and the furniture together, and that stayed as it was. Put the thing back and you bump into it again.
- Cabins don't stay open at the end any more, seen from outside, after somebody was inside. If another mod made a copy of a part's shape in the meantime, the end wall didn't come back, and you could look right through the cabin. `KSP.log` says now when that happens. A cabin that is open already is whole again once the ship loads again.

## 0.15.0

- Whole walls can only come out between the stock Mk2 cockpits and crew cabin, and between the Mk3 cockpit and passenger module. Those go together well. `wallRemovalBetween` in `Settings.cfg` lists them, and you can add your own.
- Between all other cabins it's an experimental option now, and it's off: it leaves ragged edges or gaps between some. Set `wallRemoval = true` to get the "No wall" button everywhere. Doors can always come out.
- Where you took out a wall that isn't allowed any more, it's back, with an open doorway in it. The ship remembers it: allow it and the wall is gone again.
- The seams where the wall is out between a Mk2 cockpit and a Mk2 crew cabin are gone: the surface in between gets a texture of its own that goes over from one cabin into the other, the padding runs on up to the other cabin with the dark strip along its top, and the thin cracks are closed, for the sun as well. Other cabins of about the same size but not the same shape get this too.
- The front of the Mk2 inline cockpit goes over into the crew cabin like the other joins. The cabin's white rounded end was left standing there, with a jagged edge and black slits.
- A join without its wall looks the same however the ship is turned. Before, it could come out differently in flight than in the hangar.
- The floor stays the floor when you go from room to room in the builder. Tubes, hubs, adapters and docking ports have no seats that say which way is up, so you could end up turned on your side in there. They go by the rooms they're joined to now, and the Station Parts dome without a room by its own floor.
- The 5 m Station Parts domes, when you come in from the side: the building in the middle has solid walls when you look at it from the walkway. You used to look right through them into its rooms.
- The greenhouse dome's two side doors and the habitation dome's two end doors can be walked through. The part's own painted doors were in front of them.
- The doors of the domes look right from the walkway: no strip above the frames of the side doors, no gap around the greenhouse's inner doors, and those sit at the outside of the wall, so they open without going through their own frame.
- The doors inside the habitation dome slide into the wall instead of swinging. They have no handle and no hinges but a button on the wall on each side, and what F does shows while you look through the doorway, open or shut.
- Where a dome is joined to another dome, or to a tube with a bigger doorway: no painted door standing in the passage any more, no slits in its walls, and no piece of the airlock showing under it.
- Plants, pipes and boxes in front of a dome's door cover it. The door used to show through them.
- The two deck chairs on the roof in the habitation dome can be moved or taken away in the builder, and there's a Deck Chair in the parts list. From outside you see them where you put them.
- In the builder you see the dome's floor, its glass and the outside of the building now. It was all black.
- Sides of a dome that nothing is attached to don't show a hatch any more in the builder.
- You can put things down under a dome: on the floor, against the building and on its roof. The builder only knew the rooms before.
- The Station Parts cultivation module (SDV-4 'Demeter') has solid walls when you look at its rooms from the walkway with the plants, and through its doors you see the room behind them instead of the ground outside.
- The door in the Planetary Base central hub that was always shut is an open doorway, like the others in there, and the two crates right behind it are gone. You could already walk through them.
- New equipment: the Garden Bed, a long, low bed with tomatoes, potatoes and kale. It goes wherever you put it: on the floor, a wall or a ceiling of any cabin, under a dome, and also outside (it's in the VAB's list under Utility). Beds in a row join up into a farm. With USI Life Support each one makes Supplies for two fifths of a kerbal. Needs Near Future Props.
- The workshop desk, gardens, fish tanks and lab benches always stand upright now. Pointing at a wall, or at one of the pipes and ridges on a dome's floor, used to lay them on their side. R and T still tip them if you want that.
- The workshop desk, gardens, fish tanks and the wall cabinets are put together from Near Future Props' own racks, glass boxes and pots now, like the lab benches, so they fit in with everything else. They're still the same parts: the ones on your ships just look different. The desks have a simpler look without Near Future Props.
- Lights you put in a cabin shine in there: the ones from the Lights tab, and the ship's own spotlights, dome lights and strip lights, which are in that tab too now. They also light up the floor under a dome. The lights key (U) switches them all on and off while you walk around, and a right click on one opens its menu, with a switch, its colour and blinking. They use a little power. Lamps you placed before this version get all that by themselves.
- The second door inside the greenhouse dome opens onto the walkway. From the room there was a wall in its frame.
- Under a dome, cabins outside of it don't show through the sides without a door any more.
- Typing a C in the builder's search box doesn't send you back to your seat any more, and neither does C while you're building.

## 0.14.3

- The doorway with a frame is gone. It came in with 0.13.4, one version before the ones 0.14.2 took out, so it was still there: between a Mk2 or Mk3 cockpit and its cabin, at the MMSEV command node and HDU, between Planetary Base rooms and in some others. "No wall" follows the shape the two rooms share there again, as it did up to 0.13.3.
- The rest of 0.13.4 stays: the floor that runs on level between rooms with a raised floor, the plate for "No exit", and no crack next to the hinges of doors.
- Nothing changes in saved ships: every doorway keeps the setting it has.

## 0.14.2

- The openings between rooms are the way they were in 0.13.4 again. "No wall" follows the shape the two rooms share, so a Mk2 cockpit and its cabin run into each other at a slant as before, instead of getting a doorway with a frame.
- With that, the rest of 0.14.0 and 0.14.1 is out too: the round holes between decks, the ramps, the doorways for the Mk3 and OPT cockpits, and the builder's note about parts that fold out.
- Nothing changes in saved ships: every doorway keeps the setting it has.

## 0.14.1

- A round hole between two rooms stays in line with their hatches. It used to move up to a hand's width to one side if it could be bigger there, and then it cut across the ring or the hollow a round hatch sits in, with a broad plain plate over the rest. Between a Hitchhiker and a lab, or two labs, it's now a hole in the middle of where the hatch was: half a metre across instead of nearly one, and a kerbal still fits through.
- The panel that closes what's left of an old hatch's place lies where the hatch was. Where a hatch sits in a hollow of its own, like the Hitchhiker's, the panel hung in the air in front of the hollow and the frame stood on a drum.
- In small rooms, like the 1.25 m Station Parts ones, that panel and the inside of the passage came out nearly black. They get the wall's colour now.
- Rooms in parts that fold out, like the Planetary Base greenhouse: FreeIva keeps their hatches locked until the part is deployed, so an opening only appears in flight after that. The builder says so now when you pick "No door" or "No wall" there.
- The tip on the "No wall" button says what the button has done since 0.14.0: one big room, or a doorway where the two rooms aren't the same shape.

## 0.14.0

- "No wall" between rooms that don't have the same shape makes a doorway now: one plain opening with a frame and a threshold, as big as fits between what stands in both rooms. Before, the opening followed the exact shape the two rooms shared, with every beam, shelf and groove in it, which gave ragged edges, black strips and things cut in half.
- Rooms of the same shape lose the whole wall, exactly as before: Mk1, Mk2 and Mk3 cabins, the MMSEV tubes.
- Between decks that stand on top of each other, like the round Station Parts rooms, it's a round hole with a rim, and the ladder that went through the hatch stays. The whole floor used to go, and everything that stood on it was left in the air.
- Where the two floors aren't at the same height, a ramp leads up to the doorway. The holes in the floor that some of these joins had are gone.
- Furniture, ladders and lockers behind a door are left as they are: the doorway keeps clear of them. Loose things in the way through, like bags and boxes, still go.
- Where the old hatch was bigger than the doorway, a panel in the wall's own colour closes what's left of its hole.
- Some pairs of rooms that said "the two sides are too different" get a doorway. Where there's really no room for one, the wall stays and the builder says so.
- Mk3 cockpit and passenger cabin: a doorway with a ramp, instead of the low slot of 0.13.4.
- OPT cockpit and crew cabin: a doorway. The builder said it couldn't work out the shape there.
- What gets built at an opening is lit like the walls beside it. In rooms with lamps of their own, like the Station Parts ones, it was darker than the wall, and some flat pieces came out nearly black.

## 0.13.4

- "No exit" where no piece of wall nearby fits, like in the MMSEV rooms: a plate inside the recess now, instead of a sheet that hung in front of the wall and over the handrails.
- "No wall" between rooms with a raised floor, like most of MMSEV: the floor runs on level from one into the other. There was a dip between them.
- "No wall" where a tall doorway meets a round room, like the MMSEV command node: a plain doorway with a frame. It had a ragged ceiling and black strips at its sides.
- No more crack next to the hinges of doors that got a back

## 0.13.3

- Doors that only have a front, like those of MMSEV and Planetary Base, have a back now. From the other side you looked right through them.

## 0.13.2

- The builder knows the flexible ports: their doorway has the port's name with Door and No door, instead of "Outside".
- Rooms with doors that don't swing, like those of MMSEV and Planetary Base, lost their door for good as soon as a flexible port or a docking port was on it. They keep it now, and F opens it.

## 0.13.1

- Flexible ports: no more looking outside past the tunnel when it's on a doorway that's bigger than the tunnel. There's a wall around it now.
- The sun doesn't shine through the walls of the tunnel anymore
- Doors close together: the prompt goes to the shut door you look at, not to an open one next to it or behind you. In an adapter with a docking port at the end it kept saying "Close hatch".

## 0.13.0

- The flexible docking ports of the Flexible Docking mod have an inside: a soft tunnel that bends along with the port, so kerbals can get through once it's docked. All three sizes. They can climb in it too when it stands upright.
- Not for spacewalks: with nothing docked to it, the hatch at the end stays shut.

## 0.12.1

- The builder in the hangar sees which cabins are joined by a part that kerbals can only pass through, like the Mk2 to 1.25m adapters, decouplers and fuel tanks set to Passable. Before, it showed a way outside there, so you couldn't pick a door, no door or no wall.
- A whole wall can come out over a gap of up to 4.5 m now, enough for the long Mk2 adapter. It was 3 m.
- When a fuel tank between two cabins is still Blocked, the builder says so, and how to open it.
- A wall that can't come out keeps its door frame and tunnel. They used to disappear in the hangar.

## 0.12.0

- Two buttons for testing while you build in flight, like in FreeBuildEVA. Instabuild: everything is free and finished at once, also what was still being built, and without an engineer. Bankroll: materials are free, building still takes time. What you get for free comes with full tanks, and gives nothing back when you take it out.
- A switch to take both buttons away, for each save: Difficulty Options, FreeBuild tab. They stop working too then.

## 0.11.0

- New equipment for Extraplanetary Launchpads: the Workshop Desk, a workbench with a lathe, a vise and a board full of tools. One kerbal of the same cabin works at it, and your launch pads and docks build faster. It also makes what they build from: RocketParts out of Metal, or MaterialKits and SpecializedParts with MKS. Three of them do the work of a whole Planetary Base workshop.
- New equipment: the Wall Workshop, the same for 0 G and for spaceplanes. A closed cabinet with the machine behind glass and the tools under straps, for on a wall, a floor or a ceiling.
- Whoever works at a desk is in its right-click menu. The best engineers go first, and nobody works in two places at once.

## 0.10.0

- New equipment: the Compact Garden, a planter with tomatoes, potatoes and kale under a lamp. With USI Life Support it turns Mulch and Fertilizer into Supplies for a quarter of a kerbal. Needs Near Future Props.
- New equipment: the Compact Aquaponics, a fish tank with plants on top. The fish really swim around. It makes Supplies for a fifth of a kerbal without Fertilizer, and leaves some over for a garden. Needs Near Future Props and the interiors of Station Parts Expansion Redux.
- New equipment for 0 G and for spaceplanes: the Wall Garden, the Wall Aquaponics and the Wall Lab. Closed cabinets of about 20 cm deep with handrails, that hang on a wall, a floor or a ceiling.
- Menus of equipment have all their buttons while you walk around inside, like the ones that start a lab, a recycler or a garden. Before, those were only there while you sat in a seat.

## 0.9.0

- New equipment: the Corner Lab Bench, an L-shaped lab desk with three quarters of the big Mobile Processing Lab's speed
- The Compact Lab Bench is a lot lower. It was as high as a kerbal's eyes, now they can work at it.
- The builder works in centrifuges. Furniture stands on the floor of the ring wherever you put it, spins along with it, and you can build while it spins. The still core in the middle is a cabin of its own that you can furnish too.
- Equipment works in there as well. A cryopod in the ring goes round with it, and you get in and out where you stand.
- Centrifuges and inflatable cabins from Station Parts hold more people when you add seats, and fewer when you take some out
- Walking in the VAB keeps you upright all the way round the ring
- Inside, a right click grabs the mouse to look around again, and the next one gives it back. Menus still stay open: the mouse is free until you close them. `holdToLook = true` in `Settings.cfg` keeps the way of 0.7.3.
- Tab grabs the mouse or gives it back too, whatever you point at. `mouseKey` in `Settings.cfg` picks another key.

## 0.8.0

- New equipment: the Compact Lab Bench, a small science lab for a corner of a cabin, with a glovebox, a microscope and glassware. It works like the big Mobile Processing Lab, at half the speed. The scientists in the same cabin do the work. Needs Near Future Props.
- New equipment: the Compact Cryopod, one of DeepFreeze's own cryopods for any cabin. Lay it on the floor or stand it against a wall. The lid moves and the window frosts over when someone is frozen. Needs DeepFreeze.

## 0.7.3

- Freezers: walk up to one and press Y to get in, and Y again to get out. You step out on your feet right in front of it, not into some seat far away. The others go back to the seat they came from.
- Freezing or thawing someone while you're inside no longer throws you out of the ship, moves your view or puts you back in your seat. If you freeze your own kerbal, you carry on as someone else who's aboard.
- You can get into a freezer straight after coming in from an EVA, or from any other cabin. It used to be only for those with a seat in the freezer's own cabin.
- A freezer's window is clear now, so you see who's in there. It frosts over when they're frozen.
- Other cabins stay visible when the ship changes while you're inside, like when a stage goes. They used to vanish, which left you looking into nothing where walls were taken out.
- The mouse works inside like it does outside: hold the right button to look around, let go and it's yours again. Before, a click on a menu grabbed it, and the next click closed the menu. `holdToLook = false` in `Settings.cfg` brings the game's own way back.

## 0.7.2

- Right-click equipment while you're inside to open its menu, like on parts outside. Holding the button still looks around. If it's still being built, you see how far along it is and what's missing.
- Freezers no longer look chopped up, with holes you could see the outside through
- "Get in" and "Get out" on a freezer work while you're looking around inside. Before, they could leave you without a view. If it's your own kerbal, the view goes along.
- Equipment that's still being built shows its shape, instead of a flat patch of blue

## 0.7.1

- Cabins of about the same size but a different shape, like the Mk2 cockpits and the Mk2 crew cabin, now run into each other at a slant. No more strip of wall above the opening and no dark step in the floor.
- Joining surfaces no longer glow pink in cabins that have their lighting painted on, such as the Mk2 Inline Cockpit

## 0.7.0

First public release.

- Editor for cabin interiors in the VAB, the SPH and in flight
- Doors and walls between connected cabins can be taken out, exits can be closed off
- Equipment that works: batteries, tanks, life support and more
- Working elevator and storage room in two OPT Spaceplane interiors
