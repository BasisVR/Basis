using UnityEngine;

namespace HVR.Freehand.Internal
{
    // A picture a prop gave the menu as a texture. (A plain reference.)
    internal sealed class FreehandSharedTexture
    {
        private readonly Texture _texture;

        internal FreehandSharedTexture(Texture texture) { _texture = texture; }

        internal bool IsValid { get { return _texture != null; } }

        internal Texture Texture { get { return _texture; } }
    }
}
