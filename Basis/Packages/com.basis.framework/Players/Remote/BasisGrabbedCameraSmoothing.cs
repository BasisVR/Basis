using Basis.BasisUI;
using UnityEngine;

/// <summary>
/// Takes the shake out of another player's camera while it is grabbed. Two things make it jitter: whoever holds it holds it at the end of a hand
/// that is never quite still, and the camera it belongs to only hears of it thirty times a second. Each side eases by its own person's setting:
/// the holder what is shown and sent, the owner what arrives. A small gap closes slowly and a wide one fast, so a tremor is lost and a
/// swing is not trailed.
/// </summary>
public struct BasisGrabbedCameraSmoothing
{
    public const float Longest = 0.5f;
    /// <summary>A move this far between two poses is a teleport.</summary>
    public const float TeleportDistance = 1.5f;
    // A gap of this size closes twice as fast as a tiny one, one of twice the size three times.
    private const float NearDistance = 0.03f, NearAngle = 5f;

    /// <summary>The setting, in seconds. 0 is off.</summary>
    public static float Seconds => Mathf.Clamp(BasisSettingsDefaults.GrabbedCameraSmoothing.RawValue, 0f, Longest);

    private Vector3 _position, _lastTarget;
    private Quaternion _rotation;
    private bool _running;

    /// <summary>The next pose is taken as it is: a new hold.</summary>
    public void Restart() => _running = false;

    public void Ease(ref Vector3 position, ref Quaternion rotation, float seconds, float deltaTime)
    {
        if (!_running || seconds <= 0f || Vector3.Distance(position, _lastTarget) > TeleportDistance)
        {
            _running = true;
            _position = _lastTarget = position;
            _rotation = rotation;
            return;
        }
        _lastTarget = position;
        _position = Vector3.Lerp(_position, position, Closed(Vector3.Distance(_position, position), NearDistance, seconds, deltaTime));
        _rotation = Quaternion.Slerp(_rotation, rotation, Closed(AngleBetween(_rotation, rotation), NearAngle, seconds, deltaTime));
        position = _position;
        rotation = _rotation;
    }

    /// <summary>In degrees, from the sine: Quaternion.Angle calls a tremor no turn at all.</summary>
    private static float AngleBetween(Quaternion from, Quaternion to)
    {
        Quaternion turn = Quaternion.Inverse(from) * to;
        return 2f * Mathf.Rad2Deg * Mathf.Atan2(Mathf.Sqrt(turn.x * turn.x + turn.y * turn.y + turn.z * turn.z), Mathf.Abs(turn.w));
    }

    /// <summary>How much of a gap is closed: the solution of <c>gap' = -gap * (1 + gap / near) / seconds</c>, so any number of frames ends at the same place.</summary>
    private static float Closed(float gap, float near, float seconds, float deltaTime)
    {
        if (gap <= 1e-6f)
        {
            return 1f;
        }
        float u = gap / near, left = u / (1f + u) * Mathf.Exp(-deltaTime / seconds);
        return 1f - left / (1f - left) / u;
    }
}
