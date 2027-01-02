# Interface design: Field Instrument

Refs #486. This is the binding design for the interface and HUD of milestone M11. It describes the target. The pictures are drafts and no game images: drawn by hand over computed previews of the landscape, with example values.

## Idea

The player is a colonist with basic technical training, alone on a beautiful planet, with the emergency equipment of a rescue capsule. The interface is that equipment: a plain, reliable field instrument made for bad conditions. It is quiet while all is well and exact when something is wrong.

1. **The world comes first.** A healthy player with no target sees a reticle and nothing else.
2. **Show it when it matters.** Elements appear on a change, a danger or a question, and leave again.
3. **Give a reason and a next step.** Mystery belongs to the world, never to the interface ([UX principle](World_Vision_Consolidated.md#ux-principle)).
4. **Readable before pretty.** Snow, caves, night and water are the normal case. No text without a panel behind it.
5. **One accent.** Rescue orange marks focus and the chosen target. All other colors have a fixed meaning.

![Target and tool](ui-design/hud-target.png)
![Cold and lost health](ui-design/hud-cold.png)
![Pack and chest](ui-design/pack.png)

## Why this approach

| Approach | Result |
| --- | --- |
| Everything inside the world, such as a screen on the wrist | Strong mood, but small text on a tilted surface, no fast reading in danger, and it needs hand models and animation that the game does not have. Single devices can show their state on themselves later. |
| Classic HUD with all bars always visible | Easy to learn, but it covers the landscape that the game is about. Available as a setting. |
| **Flat, contextual HUD in the style of the equipment** | Chosen. Clear view, fast reading, fits the story, and every screen can be built and tested alone. |

The Long Dark works in a similar way: [most elements are contextual, color is used sparingly, and numbers stay in the inventory](https://gamedeveloper.com/design/long-dark-survival-game-hud-ui). We keep numbers in the HUD, because the rules of this game name exact limits. A [study of a first-person shooter](https://eprints.whiterose.ac.uk/130581) found that experts were more involved and felt more in control without a HUD, so there is a setting for it.

## Places

| Place | Content | Visible |
| --- | --- | --- |
| Center | Reticle with a dark outline | on foot and while building |
| Below the reticle | Target, key, action, reason for a refusal | while something can be used or was refused |
| Top center | Compass with home, waypoint and bundle | while a target is set |
| Bottom left | Health, warmth, air, later hunger, radiation and injuries | while not normal |
| Lower center | Up to three notices, flight instruments | 4.5 s, or as long as the cause lasts |
| Bottom right | Tool, load, gained items | 4 s after a change or while overloaded |
| Lower edge | Building strip | while building |

HUD setting: **contextual** (standard), **always on**, **reticle and warnings only**. Warnings about lost health cannot be turned off.

A device in view shows its own values first and then its network, two bars in a row: what it holds, the progress of the next piece, the power that is made and used, and the stored charge. Each bar has a name and a number. Made and used share one scale. A shortage or a missing cable stands below in words. In a small window the network goes first, then the description, and the keys and the warning stay.

The building strip names the block, what the player carries and needs of each material and how much is missing, then why the preview can or cannot be placed, then the ten number keys with the number of blocks that the carried material pays for. Key 0 holds both lamps and changes between them when it is pressed again. The space between reticle and strip stays free for the preview, so notices stand at the top below the compass while the strip is open, and health and load step above it where the window is narrow. In the compact layout the ten keys show only their picture, and a long key name, such as Num 1, takes the line of the block name.

Menus share one frame: tabs at the top, lists on the left, details and actions on the right, keys at the place where they work. The world stays visible and darkened behind them. Whether it pauses follows the rules of today.

All menus use the same controls and the same behavior, `Menu` in the Interface project:

- There is one focus for arrow keys, Tab and mouse. It is a filled row with a bar, so it does not depend on the color. Each page keeps its focus while another page lies on top.
- The pointer only outlines what it is over, and a thing that always has a frame gets a thicker one. A press moves the focus.
- An entry that cannot be used stays in the list with a lock, can take the focus and says why.
- The wheel moves the list, and the selected row stays in view.
- What cannot be undone asks first, and the question starts on the safe answer. A warning about something that can be undone starts on the other one, so Enter goes on.
- A page can have a second list beside the first one, a row of slots and up to two bars. The actions belong to the last entry that was selected in a list or slot, and this entry stays marked. In the compact layout only the list in use shows, and its heading and the other one lead back and forth.
- Rows that move something are only selected by a click. Enter or a double click uses them.
- Bars of a limit end at 120 % and mark 100 %. Bars of progress end at 100 % without a mark. The change of the selected action shows before it happens: filled behind a dark gap when it adds, as a frame when it takes away.
- The note beside a heading gets a warning sign when it names a shortage. Missing things show as a number for each item.
- A page that only asks for a name starts in its text field. A wrong name keeps the text and says why.
- Enter and mouse presses only count for what has already been drawn. Escape goes one step back.

## Colors

Contrast on the panel, in front of a black and in front of a white scene:

| Name | Value | Use | Black | White |
| --- | --- | --- | ---: | ---: |
| Ink | `#0E1416` | Panels at 86 %, menus at 93 %, up to 100 % in the settings | | |
| Paper | `#ECE6D8` | Text, icons, lines | 14.9 or more | 10.0 |
| Muted | `#B4BBB6` | Secondary text, unavailable entries | 9.5 or more | 6.3 |
| Signal | `#F2A33A` | Focus, chosen target, warning | 8.9 or more | 6.0 |
| Danger | `#FF7A66` | Lost health, error | 7.3 or more | 4.9 |
| Cold | `#7CC4F0` | Cold, water | 9.7 or more | 6.5 |
| Heat | `#FF9A5C` | Heat | 8.9 or more | 5.9 |
| Good | `#8FD19E` | Done, recovering | 10.4 or more | 7.0 |

The black column is measured on solid Ink. A panel over a black scene is darker still. Selected rows are Signal with Ink as text. Color is never the only sign: each state also has an icon, a name or a shape. `StateSignTests` takes all colors away and compares the states, and the previews show every view as people with protanopia, deuteranopia and tritanopia see it. High contrast uses solid panels and brings every text to at least 7:1, so Danger, Signal, Muted, Cold and Heat need lighter values there where the panel alone is not enough.

## Type and size

- **Barlow** for text and **Barlow Condensed** in capitals for short labels and numbers. Both are under the SIL Open Font License 1.1. Units keep their case: m, km, kW.
- **DM Mono** for the console only, because its columns need characters of equal width. Same license.
- Text 22, secondary text 20, labels 22, headings 30 to 34, console 20 and 18 units. Nothing is smaller than 18 units.
- One unit is one pixel in a window of up to 1080 lines at 100 % Windows scaling. Scale = larger of display scale and window height / 1080, times 100 to 200 % from the settings, limited so that at least 960 x 540 units remain.
- Below 1280 x 720 units the compact layout applies: one list at a time, details below it.
- Spacing in steps of 8 units, outer margin 48, in compact layout 24. Corners 3, lines 2.
- Lines of running text hold at most 80 characters.

These sizes follow the Xbox Accessibility Guidelines: [18 px at 1080p on a PC and up to 200 %](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/101), and [4.5:1 for text or 7:1 with high contrast](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/102).

## Motion and icons

- Appear in 120 ms, leave in 200 ms. No bounce, no flicker, no moving background. Reduced motion switches directly.
- A danger pulses once when it begins, not all the time.
- Icons are single lines of 2 units in a field of 24 x 24, drawn by us as SVG paths.

## Technique

- The engine draws the interface into the frame of the game, after the tone curve and at the size of the window. Today separate windows lie on top of the game. Content on top of a swap chain can [force it back through the desktop compositor](https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/for-best-performance--use-dxgi-flip-model).
- `WorldsYetUnseen.Interface` holds layout and looks and knows neither renderer nor Win32. Every view also gives its content as plain text, which test scripts read and which the present panels show until the change.
- Rules of the game stay in `WorldsYetUnseen.Gameplay`. The interface reads state and sends requests.
- `HudState` holds everything that the HUD shows, as values and words without looks. Two equal states show the same, so an unchanged state needs no drawing. `HudText` writes it as the text of the present sidebar.

## Order of work

| Step | Issues, parallel within a step |
| --- | --- |
| 1 | DaveBeusing/Groundwork#613 pass, DaveBeusing/Groundwork#614 font, DaveBeusing/Groundwork#615 typed text and cursor, #486 foundation, #487 HUD state |
| 2 | #488 HUD, #489 compass, #490 flight, #491 menu controls, #497 console, DaveBeusing/Groundwork#616 holds, #496 drawing in the game |
| 3 | #492 start and worlds, #493 pause and settings, #494 pack, #495 workbench, devices, building, waypoints |
| 4 | #498 acceptance and new standard |

Each issue names the files it owns. Only #496 changes the package pin.

Not part of M11: gamepad, translations, screen reader, a planet map, and displays for rules that do not exist yet.
