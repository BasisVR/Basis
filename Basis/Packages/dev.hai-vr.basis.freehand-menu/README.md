# Basis Freehand menu

A menu to control avatars, props, and settings and actions.

Cilbox scripts in avatars, props and worlds can use `HVR.Freehand.BasisFreehandMenuShim` to create custom menus (avatars also need a *HVR Freehand Menu Item* component).

For more information, open [SHIM.md](SHIM.md).

## Design constraint

The menu was originally created for the *Grab IK* prop. Due to this use case it had to specifically to support a use case where the hand may be pointing at its own user, it needed way to interact with the menu without pointing a laser into a specific direction.

In addition it tries to avoid using the thumbstick and avoid being merely radial menu in general; while I believe thumbstick radial menus are excellent in console games and PC games, as it provides a control scheme that translates directly between a game controller into keyboard and mouse controls (which makes designing console games and porting them to PC easy), in VR we always have by default access to the hand movement, so it can be used as a control scheme instead.

Therefore the design landed into a projection of the index finger (as if it was pointing, regardless of the pose of the index finger) onto the menu, based on the middle point between the eyes. This way, the direction of the hand relative to the menu largely does not matter for interactions.

This also lets us display long lists of things, which radial menus aren't great at without previous/next pages, or a spiral staircase mechanism like the one used in Warframe.

The menu is synced to other users, except for the Avatar menu (that can be changed in the options). The menu language is translated to the local user, even if it's remote. The rationale for this is that the Freehand menu is designed used to interact with worlds and props, which are shared experiences (whereas avatar control are more personal experiences).

Having the menu visible makes it easier for users to communicate with each other and guide each other through verbal communication (or even non-verbal by pointing) through the menu interactions. Network synced menus is directly inspired from NeosVR and Resonite.

## Source layout

In `Freehand/Scripts/`:
- `FreehandMenu.cs`: the MonoBehaviour on the prefab; holds its Unity references and forwards Unity's messages to the core.
- `FreehandMenuCore.cs`: the core, which wires the areas together; run by Basis' update and render events.
- `FreehandBootstrap.cs`: loads the menu prefab when the first scene has loaded.
- `BasisFreehandMenuShim.cs`: the public API for props, worlds and avatar scripts; its internals are in `BasisFreehandMenuShim_Internal.cs`.
- `AssemblyInfo.cs`: lets the tests see internals.

Folders:
- `UI/`: `Input/`, `Layout/`, `Pages/` (page stack, router, one class per page kind), `View/` (drawing), `Widgets/`
- `Menus/`: the menu registry, the menu's own menus and its settings
- `Auxiliary/`: Avatar and Favourites rows, their order, groups and edit mode; the HVR Freehand Menu Item component
- `Bookmarks/`: the bookmarks bar
- `Props/`: the menu side of the shim (props' menus, texts, events)
- `Localization/`: the menu's translations and the props' texts
- `Networking/`: "Show menu to other users" (sending, wire format, other players' menus)
- `Data/`: settings and save files
- `State/`: per-hand state, slots, string cache
- `Basis/`: direct calls into Basis (input, locks, network, players, setting favourites, audio, Vixxy...)

## Font credits

- **Quicksand** (Latin) by Andrew Paglinawan and the Quicksand Project Authors, [SIL Open Font License 1.1](Freehand/Fonts/Quicksand/OFL.txt)
- **Resource Han Rounded** JP, KR, TW, HK and CN v0.990 (Japanese, Korean, Traditional and Simplified Chinese) by Cyano Hao, based on Source Han Sans by Adobe, [SIL Open Font License 1.1](Freehand/Fonts/ResourceHanRounded/LICENSE.txt)
- **Material Icons** by Google, [Apache License 2.0](Freehand/Fonts/MaterialIcons/LICENSE)
