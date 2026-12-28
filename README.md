# Pookzi's Dalamud plugins

## Installing

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this link in the empty box, press **+** and then the save button:

   `https://raw.githubusercontent.com/pookzi/dalamud-plugins/main/repo.json`
3. Type `/xlplugins`, search for the plugin and install it.

Updates then show up in the plugin installer by themselves.

## Design Dyes

Color pickers for the advanced dyes of **saved Glamourer designs**, the way you do on your own character.

- Needs [Penumbra](https://github.com/xivdev/Penumbra) and [Glamourer](https://github.com/Ottermandias/Glamourer).
- Open Glamourer, go to **Designs** and pick one design. The panel is next to Glamourer's window.
- `/pdye` opens the settings.
- Glamourer has no official way for other plugins to change a saved design yet, so a Glamourer update can switch the panel off until Design Dyes is updated too. Your designs aren't changed when that happens. The settings window then shows a message to report.

This is not made by the Glamourer team. Please report problems with Design Dyes here and not to them.

## Quick Channels

Type `/p` and a space, and you are in party chat. No Enter needed.

- Works for all chat channels, with the short or the long command: `/p`, `/s`, `/a`, `/y`, `/sh`, `/fc`, `/l1` to `/l8`, `/cwl1` to `/cwl8`, `/n`, `/pt` and `/e`.
- `/r` and a space answers the last person who whispered you.
- `/t First Last@World` and a space whispers that person.
- `/pchat` opens the settings.
- It only switches channels. It never sends a message for you, and what you type isn't saved or sent anywhere.

## Pookzi's Menu Bar

Six small buttons for your jobs, emotes, mounts, items, travel and everything else, plus two reminders.

- Your jobs are filled in from your gear sets. For the other lists, press **+** or drag something onto a button. Right-click something to take it out.
- **Food reminder:** shows in high-end duties (Extreme, Savage, Ultimate and the like) when you have no food or it runs out soon. Click it to eat, right-click it for another food.
- **Pot reminder:** shows when you have few or no pots for your job: when you join a party, when it fills up and when you enter a high-end duty. Click it to hide it.
- `/pmenu` opens the settings, where you can move and resize everything, hide the names under the buttons, choose which way the lists open, test the reminders and switch them off.

## Pookzi's Damage Meter

Two small lists for your party, in the style of a World of Warcraft interface.

- With [Advanced Combat Tracker](https://advancedcombattracker.com/) and its OverlayPlugin it shows ACT's numbers: in ACT, open **Plugins**, then **OverlayPlugin WSServer**, and press **Start**.
- Without ACT it counts by itself. Those numbers are approximate.
- Click a title to pick what that list shows: **Damage Done**, **Healing Done**, **Damage Taken**, **Overhealing** or **Deaths**, for this fight or all fights.
- Hold the mouse over a name for the details, such as what each ability did or what somebody died of.
- `/pmeter set` opens the settings. Tick **Move the lists** there to drag them. They move together until you untick **Link the two lists**. There are also switches to only show them inside duties or in combat.
- `/pmeter` hides or shows both lists, and so does the small button next to the time. The cog wheel beside it opens the settings.
- To use the look of your own WoW, open **Use the look of your own WoW** in the settings, press **Look for fonts and textures** and pick from what your addons have. The files stay on your computer. WoW's own fonts and textures are packed inside the game, so they don't show up.
- Only you see the lists. Nothing is sent anywhere; the plugin only talks to ACT on your own computer.

The font is [Overpass](https://github.com/RedHatOfficial/Overpass), under the SIL Open Font License.

## Pookzi's Collections

Your mounts, minions, emotes and glamour in one window, in the style of World of Warcraft's collections, with where to get what you don't have yet.

- `/pcol` opens the window, and `/pcol settings` the settings.
- **Glamour:** gear counts as collected when it is in your glamour dresser, armoire, bags, armoury, saddlebag or with a retainer. Open your glamour dresser once, so the plugin knows what is in it.
- **Outfits:** see which pieces you have, and try on everything at once.
- **Plates:** make glamour plates wherever you are. At a glamour dresser, open **Edit Plates** and the plate you want to replace, and press **Put into plate**. It replaces everything in that plate, and nothing is saved until you press **Save** in the game.
- The sources of mounts, minions and emotes come from [FFXIV Collect](https://ffxivcollect.com). The plugin downloads their public lists once a week, and you can switch that off. Nothing about you is sent.
- Drops of gear come from [LuminaSupplemental](https://github.com/Critical-Impact/LuminaSupplemental) by Critical-Impact.

Unlike the other plugins here, this one is under the [GNU General Public License, version 3](PookziCollections/LICENSE). [Credits](PookziCollections/CREDITS.txt).

## Pookzi's Auto-Sorter

Sorts your Penumbra mods into folders by what they change, each kind with its own color.

- Needs [Penumbra](https://github.com/xivdev/Penumbra). `/pmods` opens the window.
- It looks at the game files a mod changes: hair, faces, bodies, clothes, jewelry, weapons, emotes and walks, job skills, minions and mounts, housing, interface, or sounds. The mod's name and creator don't matter.
- Click a color to pick your own, and type any folder name you like. An empty name means that this kind stays where it is.
- **All my folders** lists every folder in Penumbra, also the ones you made inside others, and each can have its own color. Mods in a folder inside the right one stay there when you sort.
- New mods go to the right folder when you import them. You can switch that off.
- **Look through my mods** shows what would move where. Nothing moves until you press **Move**, and **Put back** undoes the last time.
- Got folders you sorted yourself? Name them under **Folders to leave alone**, or tick **Only mods that aren't in any folder yet**.
- Penumbra has no official way for other plugins to color folders yet, so a Penumbra update can break the colors until this plugin is updated too. Sorting doesn't depend on that.

This is not made by the Penumbra team. Please report problems with it here and not to them.
