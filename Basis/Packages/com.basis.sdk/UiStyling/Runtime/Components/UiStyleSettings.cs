using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
namespace Basis.BasisUI.Styling
{
    [AutoStaticsCleanup]
    public static partial class UiStyleSettings
    {
        public static UiStyleLibrary Library;
        public static UiStylePalette Palette;

        /// <summary>Raised once every styled component has taken new colours, for parts that colour themselves.</summary>
        public static event System.Action Updated;

        /// <summary>Goes up each time the colours of the whole menu were set again.</summary>
        public static int Version { get; private set; }

        // Runtime clone the palette is applied to, so the StylePalette asset is never mutated at runtime.
        private static UiStylePalette _runtimePalette;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRuntimeClone()
        {
            _runtimePalette = null;
        }

        public static UiStyleLibrary GetActiveStyles()
        {
            #if UNITY_EDITOR
                // In the editor, use AssetDatabase directly instead of Addressable.
                if (Library == null)
                {
                    Library = AssetDatabase.LoadAssetAtPath<UiStyleLibrary>(
                        "Packages/com.basis.sdk/Settings/StyleLibrary.asset");
                }
                // In editor, never fall through to Addressables
                if (Library == null)
                {
                    BasisDebug.LogError("Missing Library! Asset not found at expected path.");
                }
                return Library;
            #else
                // At runtime, Addressables is the correct loading mechanism.
                if (Library == null)
                {
                    var Data = Addressables.LoadAssetAsync<UiStyleLibrary>("StyleLibrary");
                    Library = Data.WaitForCompletion();
                }
                if (Library == null)
                {
                    BasisDebug.LogError("Missing Library!");
                }
                return Library;
            #endif
        }

        public static UiStylePalette GetActivePalette()
        {
            #if UNITY_EDITOR
                if (Palette == null)
                {
                    Palette = AssetDatabase.LoadAssetAtPath<UiStylePalette>(
                        "Packages/com.basis.sdk/Settings/StylePalette.asset");
                }
                if (Palette == null)
                {
                    BasisDebug.LogError("Missing Palette! Asset not found at expected path.");
                }
            #else
                if (Palette == null)
                {
                    var Data = Addressables.LoadAssetAsync<UiStylePalette>("StylePalette");
                    Palette = Data.WaitForCompletion();
                }
                if (Palette == null)
                {
                    BasisDebug.LogError("Missing Palette!");
                }
            #endif

            if (Application.isPlaying)
            {
                if (_runtimePalette == null && Palette != null)
                {
                    _runtimePalette = Object.Instantiate(Palette);
                }
                return _runtimePalette;
            }
            return Palette;
        }

        public static void SetActiveStyles(UiStyleLibrary library)
        {
            Library = library;
            UpdateAllStyleComponents();

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(Library);
#endif
        }

        public static void SetActivePalette(UiStylePalette palette)
        {
            Palette = palette;
            UpdateAllStyleComponents();

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(Palette);
#endif
        }

        /// <summary>
        /// While this is on, parts take over colours only. Sizes, fonts and pictures cannot change with a colour, and looking
        /// them up again for the whole menu is most of the work.
        /// </summary>
        internal static bool ColorsOnly { get; private set; }

        /// <summary>New colours for parts that are already known, for a colour that is being dragged.</summary>
        public static void Recolor(BaseUiStyleComponent[] components)
        {
            ColorsOnly = true;
            try
            {
                for (int Index = 0; Index < components.Length; Index++)
                {
                    BaseUiStyleComponent component = components[Index];
                    if (component && component.enabled)
                    {
                        component.ApplyActiveStyle();
                    }
                }
            }
            finally
            {
                ColorsOnly = false;
            }
            Version++;
            Updated?.Invoke();
        }

        private static readonly System.Collections.Generic.List<BaseUiStyleComponent> _fresh = new System.Collections.Generic.List<BaseUiStyleComponent>();

        /// <summary>A part that was just made has the colours it was built with. This gives it the player's.</summary>
        public static void RecolorNew(GameObject instance)
        {
            if (!UiColors.PaletteChanged)
            {
                return;
            }
            ColorsOnly = true;
            try
            {
                instance.GetComponentsInChildren(true, _fresh);
                for (int Index = 0; Index < _fresh.Count; Index++)
                {
                    if (_fresh[Index].enabled)
                    {
                        _fresh[Index].ApplyActiveStyle();
                    }
                }
            }
            finally
            {
                ColorsOnly = false;
                _fresh.Clear();
            }
        }

        public static void UpdateAllStyleComponents()
        {
            // This works at runtime too (2022+). If you're on older Unity, switch to Object.FindObjectsOfType<BaseUiStyleComponent>()
            BaseUiStyleComponent[] components =
                Object.FindObjectsByType<BaseUiStyleComponent>(
                    FindObjectsInactive.Include);

            foreach (BaseUiStyleComponent comp in components)
            {
                if (!comp || !comp.enabled) continue;

                UiStyleUtilities.RecordComponent(comp); // assuming this is runtime-safe
                comp.ApplyActiveStyle();
            }
            Version++;
            Updated?.Invoke();
        }
    }
}
