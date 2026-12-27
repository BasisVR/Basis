using UnityEngine;

/// <summary>
/// The default avatar. Worn by a remote player it only stands in for an avatar that is not there: it looks as it does and shows in
/// reflections, but lights nothing. The local player's lights as any avatar does.
/// </summary>
[DisallowMultipleComponent]
public sealed class BasisStandInAvatar : MonoBehaviour
{
    public static bool Is(Renderer renderer)
    {
        return renderer != null && renderer.gameObject.layer == BasisLayerMapper.RemoteAvatarLayer && renderer.GetComponentInParent<BasisStandInAvatar>(true) != null;
    }
}
