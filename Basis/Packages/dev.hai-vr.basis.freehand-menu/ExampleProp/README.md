# ExampleProp

Living documentation: a small Cilbox prop that uses the Freehand menu package (`dev.hai-vr.basis.freehand-menu`, see its SHIM.md).
Drop `ExampleProp.prefab` in a scene and build it with the Basis prop build window. Read `FreehandExample.cs` (the MonoBehaviour: it creates the menu on Start); each menu feature is commented where it is used.
The smiley is `FreehandExampleEmote.cs` and the chat is `FreehandExampleChat.cs`: plain classes owned by the MonoBehaviour (its menu listeners, keyboard callback and network messages forward to them).
The menu texts are one JSON file per language in `Locale/`: `ExampleProp.en.json`, `.ja.json`, `.ko.json`, `.zh-Hans.json`, `.zh-Hant.json`, `.es.json`, `.es-MX.json`, `.de.json`, `.fr.json`, `.it.json`, `.pt.json`, `.nl.json`, `.ru.json`, `.ar.json`, `.ur.json`, `.hi.json`, `.bn.json` (all the languages of the menu) (the prefab hands them to the script).

The prop is a 15 cm rigidbody cube that can be picked up (Basis' `BasisPickupInteractable`, hand stealing off) and is synced with `BasisPickupSyncNetworking`. The root menu's line is drawn towards the cube (`FreehandRootMenu.Anchor`); its hover colour is pure cyan.

Menu (CenterAndSides): bottom = 24 h clock (Unclickable, LabelRaw, updated every second with SetLabelRaw); right = smiley (a custom icon: a picture without text, given to the menu with `OnIconRequested` and `SendIconTexture`; spawns the emoji with the Emotes prop's motion, made by one ParticleSystem whose modules are set in the prefab);
left = "Send message" (Basis keyboard; the text becomes the item's caption and floats above your head, upright, facing the viewer) and "Erase" (HiddenButTakesSpace until a message exists).

- The chat text uses the Freehand menu's own fonts (the prefab holds 8 chat slots x 6 font sets of TextMeshPro; the chat class only sets text). The font set follows the language of the player who wrote the message.
- Late joiners do not see messages sent before they arrived.
