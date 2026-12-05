# Freehand shim API

Using the Freehand Menu Shim, you can create custom menus that can be accessed through the Freehand menu.
- The menus of both worlds and props end up in the *Prop* sub-menu: for the Freehand menu, a world that creates menu items counts as a prop.
- The menus of avatars need a **HVR Freehand Menu Item** component.
  - The `id` of the *HVR Freehand Menu Item* component needs to be either the `UUID`, the `menuId`, or an `id`.

In general, this is how it goes:
- Instantiate the `BasisFreehandMenuShim`.
- Generate a UUID, and to use as `systemUuid`. This is used to prevent conflicts between multiple systems created by different authors that have the same name, when creating bookmarks.
- Choose a `menuId` for your menu.
- Declare all the items of your menus on `Start()`. All items must have a unique `itemId`.
  - If you have some items that need to hide at first, use the `Hidden` or `HiddenButTakesSpace` flag.
  - Not all menu items need to be clickable. Consider using the `Unclickable` flag to display information.
- Add all of your localizations.
  - By default, the `itemId` is used as the localization key.
  - If you have multiple menu items that are the same word with the same meaning, you can use the second parameter after `itemId` called `localizationKey` to make them different.
- To respond to events, add listeners to the items before `AddRoot`: `OnPress`, `OnRelease`, `OnHoverStart` and `OnHoverEnd`. For `OnPress` the constructor takes it directly: `new FreehandItem(id, OnPress)` or `new FreehandItem(id, localizationKey, OnPress)`.
  - An event is only raised for an item that has a listener for it: an item with no `OnPress` listener tells the prop nothing when clicked.
  - In `Update()`, call `_freehand.PumpEvents()`: the listeners are called then, on your thread, in the order the events happened.
- Use `SetLabelKey` if you want to dynamically change the text of that menu item.

## Quick start

```csharp
private BasisFreehandMenuShim _freehand;

public TextAsset japaneseTexts; // ja.json

void Start()
{
    _freehand = new BasisFreehandMenuShim(this);

    // This is the language that you want your prop users to default to if a localization doesn't exist.
    // Typically it's "en".
    // Use language codes like "en" or "ja".
    _freehand.SetFallbackLanguage("en");

    // You can define localization keys from a dictionary, or from a JSON TextAsset, or from a JSON string.
    _freehand.AddLocalization("en", new Dictionary<string, string>
    {
        { "menu.main", "My prop" },
        { "red", "Red" },
        { "menu.more", "More" },
        { "blue", "Blue" },
        { "logo", "Logo" }
    });
    _freehand.AddLocalization("fr", new Dictionary<string, string>
    {
        { "red", "Rouge" },
        { "menu.more", "Plus" }
    });
    // The same from a JSON file of the project (see ja.json below), assigned in the Inspector
    _freehand.AddLocalization("ja", japaneseTexts);

    _freehand.AddRoot(new FreehandRootMenu(
        "00000000-0000-0000-0000-000000000000", // Generate a new UUID, replace this.
        // Do NOT generate a new UUID every time this runs, this must be a stable UUID when new versions of the prop are deployed.
        // This will be used as an identifier for the Bookmarks in the Freehand menu.
        "main", // This is the menuId.
        "menu.main", // This is the localization key of the title. This is mandatory.
        new FreehandMenu
        {
            Layout = FreehandLayout.Vertical,
            Items =
            {
                // The first parameter is the itemId that refers to this item uniquely within this Root. It must not be reused in the sub-menus either.
                // This itemId is also used as a localization key, unless the second optional parameter is defined (explained below).
                new FreehandItem("red", OnItemPressed), // The OnPress listener can be given to the constructor.
                new FreehandItem("logo") { CustomIcon = "logo" },

                // This item has two identifiers:
                // - The first parameter is the itemId, it obeys the same rules as explained above, however
                // - The second parameter is now the localization key, which is used to look up the label. There are two purposes to this:
                //   - You can have multiple ids that refer to the same localization key, so you only need to translate the same word once.
                //   - You can dynamically change the label of this key to something else using SetLabelKey(menuId, itemId, localizationKey).
                new FreehandItem("more", "menu.more", OnItemPressed) // id, localization key, OnPress listener
                {
                    Icon = FreehandIconRef.FromName("folder"),
                    Submenu = new FreehandMenu() // Titled by the label of this item
                    {
                        Layout = FreehandLayout.RadialClockwise,
                        Items = { new FreehandItem("blue", e => Debug.Log(e.Id)) } // a lambda works too
                    }
                }
            }
        })
    {
        HasThemeColor = true, // Optional.
        ThemeColor = new Color(0.2f, 0.7f, 0.4f),
        Anchor = transform // Optional: the menu draws a line to this Transform's position when the player aims at the menu.
    });
}

// Listeners go on the items before AddRoot, which copies the tree.
// OnPress can be given to the constructor: new FreehandItem(id, OnPress) or new FreehandItem(id, localizationKey, OnPress).
private void OnItemPressed(FreehandInteractionEvent e)
{
    // e.Id is "red" or "more"; e.Hand is FreehandHand.LeftHand, RightHand or NonHand; e.EventType is FreehandInteractionEventType.Press
}
// The other listeners are added with += on the item: item.OnRelease, item.OnHoverStart and item.OnHoverEnd.

void Update()
{
    _freehand.PumpEvents(); // calls the listeners
}

// Subscribe once (before or after AddRoot): _freehand.OnIconRequested += OnIconRequested;
void OnIconRequested(string iconName)   // raised by PumpEvents
{
    // the menu wants the picture of a CustomIcon item; iconName is "logo"
    Texture picture = MyPicture(iconName); // a texture you keep alive; null if there is none
    if (picture == null) _freehand.SkipIcon(iconName);
    else _freehand.SendIconTexture(iconName, picture);
}

void OnDestroy() { _freehand.Stop(); }
```

`ja.json`, a text file in the project assigned to `japaneseTexts`:

```json
{
  "menu.main": "私のプロップ",
  "red": "赤",
  "menu.more": "もっと",
  "blue": "青",
  "logo": "ロゴ"
}
```

### FreehandLayout

| Value | Layout |
|---|---|
| `Vertical` | One column. |
| `Settings` | Two columns with the label and the value: Right-aligned, left-aligned, except items that have the Centered flag. |
| `Horizontal` | One row. |
| `RadialClockwise` | Items placed in a circle, with the first item always at the top, going clockwise. |
| `Cardinal` | Up, Down, Left, Right. |
| `RadialUpDown` | Items placed in a circle, but items are defined using the "Up, Down, Left, Right" system, which may help preserve muscle memory. |
| `CenterAndSides` | A row of items at the top, a row at the bottom, a right-aligned column on the left, a left-aligned column on the right. |

### FreehandItemFlags

| Value | Effect |
|---|---|
| `Submenu` | A sub-menu opens once clicked. |
| `Unclickable` | Cannot be clicked. It will still trigger `HoverStart` and `HoverEnd` events. |
| `CloseMenuOnRelease` | Closes the menu of the corresponding hand when the click is released. Intended for situations where clicking the item would open the keyboard. |
| `Centered` | When the layout is of type `Settings`, this ignores the two-column layout and displays this item centered. |
| `ValueIsCaption` | The value is written below the label using a smaller font. |
| `Hidden` | This item is not drawn, and takes no visible space. |
| `HiddenButTakesSpace` | This item is not drawn, cannot be clicked, but leaves an empty space. Intended to preserve muscle memory. |
| `LeftHandOnly` `RightHandOnly` `NonHandOnly` | Only show in specific modes. If none of them is specified, it shows everywhere. |
| `IconLeftSide` `IconRightSide` | The icon is always on a specific side of the label, otherwise it uses the default behaviour, which may put it on the left or the right side depending on the sub-menu type and the position of the item in that sub-menu. |

`FreehandItemList { Default, Up, Down, Left, Right }`: `Up`, `Down`, `Left` and `Right` are used for the sub-menus of type `RadialUpDown` and `CenterAndSides`.
