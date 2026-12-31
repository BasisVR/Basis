using Basis.Scripts.Device_Management.EyeTracking;

namespace Basis.BasisUI
{
    /// <summary>
    /// Tells the user that the face tracking program seems slowed down by Windows 11, see <see cref="BasisFaceTrackingInput.ReportThrottled"/>.
    /// The same message is a card in Tracker Settings and an entry in the notifications.
    /// </summary>
    internal static class BasisFaceTrackingThrottledNotice
    {
        private const string Key = "trackerLinking.eyeFace.throttled";

        public static string Title => BasisLocalization.Get(Key);

        public static string Body
        {
            get
            {
                float updates = BasisFaceTrackingInput.ThrottledUpdatesPerSecond, changes = BasisFaceTrackingInput.ThrottledChangesPerSecond;
                string rates = BasisLocalization.Get(changes > 0f && changes < updates ? Key + ".rates" : Key + ".rate");
                return string.Format(rates, updates.ToString("0"), changes.ToString("0")) + "\n\n" + BasisLocalization.Get(Key + ".advice");
            }
        }

        public static void Notify()
        {
            BasisDebug.LogWarning($"{Title}: {BasisFaceTrackingInput.ThrottledUpdatesPerSecond:0} updates per second, {BasisFaceTrackingInput.ThrottledChangesPerSecond:0} changes per second.", BasisDebug.LogTag.Device);
            BasisNotificationCenter.AddPending(Title, Body, AddressableAssets.Sprites.Information, reopen: () => BasisFeatureDetectedPrompt.ShowNotice(
                Title, Body, "BasisFaceTrackingThrottledNotice", BasisLocalization.Get("ui.ok"), forceShow: true));
        }
    }
}
