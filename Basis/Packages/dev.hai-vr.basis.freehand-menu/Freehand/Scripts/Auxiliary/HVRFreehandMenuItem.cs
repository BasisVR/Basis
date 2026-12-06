// HVR Freehand Menu Item: put in an avatar, it shows a menu or an item that a script of that avatar gave to the Freehand menu (BasisFreehandMenuShim.AddRoot), in the Freehand menu's
// Avatar page, where the HVR Vixxy Menu Items are (under a Vixxy folder: in that folder). An avatar's menus are shown nowhere else, and only to the player who wears the avatar.
// The id is looked up among the menus of the worn avatar, in this order: the PropUuid of a root (the row opens that root menu), the Id of a menu (a root's Id, or the Id of the item that opens a
// sub-menu: the row opens that menu), the Id of an item (the row is that item: its label and value, and clicking it does what clicking it in its menu does). While nothing matches, there is no row.
// Read by Basis/FreehandVixxy.cs and Auxiliary/FreehandAvatarRows.cs.

using UnityEngine;

namespace HVR.Freehand
{
    [AddComponentMenu("HVR.Basis/HVR Freehand Menu Item")]
    public class HVRFreehandMenuItem : MonoBehaviour
    {
        [Tooltip("The PropUuid of a root menu, the Id of a menu, or the Id of an item, that a script of this avatar gives to the Freehand menu (looked up in that order).")]
        [SerializeField] internal string id = "";

        /// <summary>The PropUuid of a root menu, the Id of a menu, or the Id of an item (looked up in that order).</summary>
        public string Id => id;
    }
}
