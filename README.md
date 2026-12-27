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
- `/designdyes` opens the settings.
- Glamourer has no official way for other plugins to change a saved design yet, so a Glamourer update can switch the panel off until Design Dyes is updated too. Your designs aren't changed when that happens. The settings window then shows a message to report.

This is not made by the Glamourer team. Please report problems with Design Dyes here and not to them.

## Quick Channels

Type `/p` and a space, and you are in party chat. No Enter needed.

- Works for all chat channels, with the short or the long command: `/p`, `/s`, `/a`, `/y`, `/sh`, `/fc`, `/l1` to `/l8`, `/cwl1` to `/cwl8`, `/n`, `/pt` and `/e`.
- `/r` and a space answers the last person who whispered you.
- `/t First Last@World` and a space whispers that person.
- `/quickchannels` opens the settings.
- It only switches channels. It never sends a message for you, and what you type isn't saved or sent anywhere.

## Pookzi's Damage Meter

Two small lists for your party, in the style of a World of Warcraft interface.

- With [Advanced Combat Tracker](https://advancedcombattracker.com/) and its OverlayPlugin it shows ACT's numbers: in ACT, open **Plugins**, then **OverlayPlugin WSServer**, and press **Start**.
- Without ACT it counts by itself. Those numbers are approximate.
- Click a title to pick what that list shows: **Damage Done**, **Healing Done**, **Damage Taken**, **Overhealing** or **Deaths**, for this fight or all fights.
- Hold the mouse over a name for the details, such as what each ability did or what somebody died of.
- `/pookzimeter` opens the settings. Tick **Move the lists** there to drag them. They move together until you untick **Link the two lists**.
- To use the look of your own WoW, open **Use the look of your own WoW** in the settings, press **Look for fonts and textures** and pick from what your addons have. The files stay on your computer. WoW's own fonts and textures are packed inside the game, so they don't show up.
- Only you see the lists. Nothing is sent anywhere; the plugin only talks to ACT on your own computer.

## Pookzi's Menu Bar

Six small buttons that each open a list: **Jobs**, **Emotes**, **Mounts**, **Items**, **Travel** and **Other**. With them you need fewer hotbars.

- Your jobs are filled in from your gear sets, in rows by role. Click one to change to it.
- The other lists start empty. Press the **+** in an open list and pick from what your character has: emotes, mounts, minions, fashion accessories, facewear, items from your bags, macros and the game's own menus. You can also drag something from the game onto a button.
- Right-click something in a list to take it out.
- `/pookzimenu` opens the settings, where you can move and resize the buttons, hide the ones you don't need and choose which lists stay open after a click.
- A click does the same as clicking it on a hotbar. Your hotbars and gear sets stay as they are.

The font in the damage meter and the menu bar is [Overpass](https://github.com/RedHatOfficial/Overpass), under the SIL Open Font License.
