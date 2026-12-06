using UnityEngine;

namespace HVR.Freehand.Internal
{
    // The MonoBehaviour on the Freehand menu prefab, kept as small as possible: it owns what Unity serializes (the references the builder assigns, below) and forwards Unity's
    // messages to the menu (FreehandMenuCore; see FreehandMenuCore.cs for the description of the menu and its areas). The script GUID of this file is the one the prefab refers to.
    internal sealed class FreehandMenu : MonoBehaviour
    {
        // ---- References assigned by the builder ----
        [SerializeField] internal Transform menuTextRoot;           // 3456 TextMeshPro children, see TextIndex: ((set * 2 + hand) * 3 + kind) * 64 + slot; 3456 = the desktop pointer
        [SerializeField] internal Transform menuLinesRoot;          // 20 two-bone capsules (see Cap*); each has the children bone A, bone B
        [SerializeField] internal AudioSource menuClickSource;
        [SerializeField] internal AudioClip menuClickClip;
        [SerializeField] internal Transform menuGhostRoot;          // 512 TextMeshPro children: the read-only copies of other players menus, (ghost * 64 + slot) * 2 + (0 label, 1 value); then one template per font set
        [SerializeField] internal Transform menuBackRoot;           // 6 owners (hand 0, hand 1, ghost 0-3) x 64 slots
        [SerializeField] internal Transform menuIconRoot;           // 2 * IconQuads squares (hand * IconQuads + n): a quad with FreehandMenuIcon.shader, each gets its own material at run time
        [SerializeField] internal Transform menuHueRoot;            // 2 objects: the colour picker of each hand (FreehandMenuHue.shader)
        [SerializeField] internal Transform menuDotsRoot;           // 2 children: the cursor of each hand, a quad with FreehandMenuDot.shader (also the desktop pointer)
        [SerializeField] internal Transform menuPlateRoot;          // 24 TextMeshPro children: 0-1 the plates of the hands, 2-5 the plates of the ghosts, 6-14 the knock materials of the font sets, 15-23 the same depth-tested
        [SerializeField] internal Transform menuDiscRoot;           // 6 children: the disc of a slider (0-1 per local hand, 2-5 per ghost), a flat white disc with a soft shadow in the XY plane
        [SerializeField] internal Shader menuGlowShader;            // FreehandMenuGlow.shader, the faint background (its material is made at run time)

        // The menu: everything but what Unity serializes. Made in Awake; Unity's messages are passed on to it.
        private FreehandMenuCore _core;

        internal FreehandMenuCore Core { get { return _core; } }

        private void Awake()
        {
            _core = new FreehandMenuCore(this);
            _core.Awake();
        }

        private void Start() { _core?.Start(); }

        private void OnEnable() { _core?.OnEnable(); }

        private void OnDisable() { _core?.OnDisable(); }

        private void OnDestroy()
        {
            _core?.OnDestroy();
            _core = null;
        }
    }
}
