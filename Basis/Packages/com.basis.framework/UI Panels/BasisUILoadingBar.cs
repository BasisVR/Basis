
using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI.Styling;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace Basis.Scripts.UI.UI_Panels
{
    [Serializable]
    public class LoadingOperationData
    {
        public string Key;
        public float Percentage;
        public string Display;
        public float ExpiresAt;
        [NonSerialized] public double StartedAt;
        [NonSerialized] public float Furthest;
        [NonSerialized] public bool Unknown;

        public LoadingOperationData(string key, float percentage, string display)
        {
            Key = key;
            Percentage = percentage;
            Display = display;
        }

        /// <summary>A report below one percent starts the load again, anything else never goes back.</summary>
        public static float Hold(float furthest, float percentage)
        {
            return percentage < 1f ? percentage : Mathf.Max(furthest, percentage);
        }
    }

    [AutoStaticsCleanup]
    public partial class BasisUILoadingBar : BasisUIBase
    {
        public TextMeshPro TextMeshPro;
        public SpriteRenderer Renderer;
        public static BasisUILoadingBar Instance;
        public const string LoadingBar = "Packages/com.basis.sdk/Prefabs/UI/Loading Bar.prefab";

        public Vector3 Position = new Vector3(12, -1.6f, 0);
        public Quaternion Rotation;
        public Vector3 Scale = new Vector3(4, 4, 4);

        private BasisLoadingBarLook look;

        public static event Action<string, float, bool> OnDisplayChanged;

        public static string CurrentDisplay { get; private set; } = string.Empty;
        public static float CurrentPercentage { get; private set; }
        public static bool HasDisplay { get; private set; }
        public static string CurrentText { get; private set; } = string.Empty;
        /// <summary>What is shown does not know how far it is.</summary>
        internal static bool CurrentUnknown => HasDisplay && GetDisplayedOperation() is { Unknown: true };

        private static readonly List<LoadingOperationData> loadingOperations = new List<LoadingOperationData>();
        private static bool hudSuppressed;
        private static bool displaySuppressed;

        private static bool IsRoutedElsewhere => hudSuppressed && OnDisplayChanged != null;

        public const float StaleOperationTimeout = 30f;
        private const string Separator = " \u00B7 ";
        private static Coroutine expirySweepCoroutine;
        private static MonoBehaviour expirySweepHost;
        [NoAutoStaticsCleanup] private static readonly WaitForSeconds expirySweepInterval = new WaitForSeconds(0.25f);

        public static void Initialize()
        {
            BasisSceneLoad.progressCallback.OnProgressReport += ProgressReport;
            BasisLocalPlayer.Instance.ProgressReportAvatarLoad.OnProgressReport += ProgressReport;
        }

        public static void DeInitialize()
        {
            BasisSceneLoad.progressCallback.OnProgressReport -= ProgressReport;
            BasisLocalPlayer.Instance.ProgressReportAvatarLoad.OnProgressReport -= ProgressReport;
        }

        // Cached delegate + queue avoids per-call closure allocation (~80 bytes GC per call)
        static readonly ConcurrentQueue<(string UniqueID, float Progress, string Info, float Lifetime, bool Unknown)> _pendingReports = new();
        [NoAutoStaticsCleanup] static readonly Action _processPendingReports = ProcessPendingReports;
        [NoAutoStaticsCleanup] static readonly Action _closeLoadingBarNow = CloseLoadingBarNow;

        public static void ProgressReport(string UniqueID, float progress, string info)
        {
            ProgressReportTransient(UniqueID, progress, info, StaleOperationTimeout);
        }

        public static void ProgressReportTransient(string UniqueID, float progress, string info, float lifetimeSeconds)
        {
            _pendingReports.Enqueue((UniqueID, progress, info, lifetimeSeconds, false));
            BasisDeviceManagement.EnqueueOnMainThread(_processPendingReports);
        }

        /// <summary>For work without a known percentage. The classic bar draws <paramref name="classicProgress"/> instead.</summary>
        public static void ProgressReportUnknown(string UniqueID, float classicProgress, string info, float lifetimeSeconds)
        {
            _pendingReports.Enqueue((UniqueID, classicProgress, info, lifetimeSeconds, true));
            BasisDeviceManagement.EnqueueOnMainThread(_processPendingReports);
        }

        static void ProcessPendingReports()
        {
            while (_pendingReports.TryDequeue(out var report))
            {
                if (report.Progress >= BasisProgressReport.MaxValue)
                {
                    RemoveDisplayNow(report.UniqueID, true);
                }
                else
                {
                    AddOrUpdateDisplay(report.UniqueID, report.Progress, report.Info, report.Lifetime, report.Unknown);
                }
            }
        }

        public static void SetHudSuppressed(bool suppressed)
        {
            if (hudSuppressed == suppressed)
            {
                return;
            }
            hudSuppressed = suppressed;

            if (suppressed)
            {
                DestroyHud();
            }
            else if (HasDisplay)
            {
                ProcessQueue();
            }
        }

        public static void SetDisplaySuppressed(bool suppressed)
        {
            if (displaySuppressed == suppressed)
            {
                return;
            }
            displaySuppressed = suppressed;

            if (suppressed)
            {
                DestroyHud();
                SetDisplayState(string.Empty, 0f, false);
            }
            else
            {
                ProcessPendingReports();
                if (!HasDisplay)
                {
                    ProcessQueue();
                }
            }
        }

        public static void CloseLoadingBar()
        {
            BasisDeviceManagement.EnqueueOnMainThread(_closeLoadingBarNow);
        }

        private static void CloseLoadingBarNow()
        {
            CloseLoadingBarNow(false);
        }

        private static void CloseLoadingBarNow(bool finished)
        {
            StopExpirySweep();
            loadingOperations.Clear();
            if (Instance != null && Instance.look != null)
            {
                Instance.look.Leave(finished);
            }
            else
            {
                DestroyHud();
            }
            SetDisplayState(string.Empty, 0f, false);
        }

        internal static void CloseFaded(BasisUILoadingBar bar)
        {
            if (Instance == bar)
            {
                DestroyHud();
            }
        }

        public static void AddOrUpdateDisplay(string key, float percentage, string display)
        {
            AddOrUpdateDisplay(key, percentage, display, StaleOperationTimeout);
        }

        public static void AddOrUpdateDisplay(string key, float percentage, string display, float lifetimeSeconds)
        {
            AddOrUpdateDisplay(key, percentage, display, lifetimeSeconds, false);
        }

        private static void AddOrUpdateDisplay(string key, float percentage, string display, float lifetimeSeconds, bool unknown)
        {
            LoadingOperationData operation = FindOperation(key);
            bool changed;
            if (operation == null)
            {
                operation = new LoadingOperationData(key, percentage, display) { StartedAt = Time.realtimeSinceStartupAsDouble };
                loadingOperations.Add(operation);
                changed = true;
            }
            else
            {
                changed = operation.Percentage != percentage || operation.Display != display || operation.Unknown != unknown;
                operation.Percentage = percentage;
                operation.Display = display;
            }
            operation.Furthest = LoadingOperationData.Hold(operation.Furthest, percentage);
            operation.Unknown = unknown;
            operation.ExpiresAt = Time.time + lifetimeSeconds;
            StartExpirySweep();
            if (changed || (Instance == null && !IsRoutedElsewhere))
            {
                ProcessQueue();
            }
        }

        public static void RemoveDisplay(string key)
        {
            BasisDeviceManagement.EnqueueOnMainThread(() => RemoveDisplayNow(key, false));
        }

        private static void RemoveDisplayNow(string key, bool finished)
        {
            LoadingOperationData operation = FindOperation(key);
            if (operation == null)
            {
                return;
            }
            loadingOperations.Remove(operation);

            if (loadingOperations.Count > 0)
            {
                ProcessQueue();
            }
            else
            {
                CloseLoadingBarNow(finished);
            }
        }

        private static LoadingOperationData FindOperation(string key)
        {
            int count = loadingOperations.Count;
            for (int Index = 0; Index < count; Index++)
            {
                if (loadingOperations[Index].Key == key)
                {
                    return loadingOperations[Index];
                }
            }
            return null;
        }

        private static void ProcessQueue()
        {
            LoadingOperationData operation = GetDisplayedOperation();
            if (operation == null || displaySuppressed)
            {
                return;
            }

            if (!IsRoutedElsewhere && Instance == null && Basis.Scripts.Common.BasisAppConfig.Feature(Basis.Scripts.Common.BasisAppConfig.LoadingBar))
            {
                BasisUIBase.OpenMenuNow(LoadingBar);
            }

            SetDisplayState(operation.Display, UiLook.IsNew ? operation.Furthest : operation.Percentage, true);
        }

        private static LoadingOperationData GetDisplayedOperation()
        {
            int count = loadingOperations.Count;
            return count > 0 ? loadingOperations[count - 1] : null;
        }

        private static void SetDisplayState(string display, float percentage, bool active)
        {
            CurrentDisplay = display ?? string.Empty;
            CurrentPercentage = percentage;
            HasDisplay = active;
            CurrentText = BuildCurrentText();
            PublishDisplay();
        }

        private static void PublishDisplay()
        {
            if (HasDisplay && Instance != null)
            {
                Instance.UpdateDisplay(CurrentPercentage, CurrentText);
            }

            OnDisplayChanged?.Invoke(CurrentDisplay, CurrentPercentage, HasDisplay);
        }

        private static string BuildCurrentText()
        {
            LoadingOperationData operation = HasDisplay ? GetDisplayedOperation() : null;
            if (operation == null)
            {
                return string.Empty;
            }
            if (UiLook.IsNew)
            {
                return operation.Unknown && CurrentDisplay.Length > 0 ? CurrentDisplay : FormatDisplay(CurrentPercentage, CurrentDisplay);
            }
            return FormatDisplay(CurrentPercentage, CurrentDisplay, Time.realtimeSinceStartupAsDouble - operation.StartedAt);
        }

        private static void RefreshCurrentText()
        {
            if (!HasDisplay)
            {
                return;
            }
            string text = BuildCurrentText();
            if (string.Equals(text, CurrentText, StringComparison.Ordinal))
            {
                return;
            }
            CurrentText = text;
            PublishDisplay();
        }

        private static void DestroyHud()
        {
            if (Instance != null)
            {
                Instance.CloseThisMenu();
                Instance = null;
            }
        }

        private void UpdateDisplay(float percentage, string text)
        {
            if (TextMeshPro == null || Renderer == null)
            {
                return;
            }
            if (look != null)
            {
                LoadingOperationData operation = GetDisplayedOperation();
                look.Show(operation?.Key, CurrentDisplay, percentage, operation != null && operation.Unknown);
                return;
            }
            TextMeshPro.text = text;
            float value = percentage / 4f;
            Renderer.size = new Vector2(value, 2);
        }

        public static string FormatDisplay(float percentage, string display)
        {
            return FormatDisplay(percentage, display, -1d);
        }

        public static string FormatDisplay(float percentage, string display, double elapsedSeconds)
        {
            string text = Mathf.RoundToInt(percentage).ToString(CultureInfo.InvariantCulture) + "%";
            if (!string.IsNullOrEmpty(display))
            {
                text = display + Separator + text;
            }
            if (elapsedSeconds >= 1d)
            {
                text += Separator + FormatDuration(elapsedSeconds);
            }
            return text;
        }

        public static string FormatDuration(double seconds)
        {
            long whole = (long)Math.Max(0d, Math.Floor(seconds));
            if (whole < 60L)
            {
                return BasisLoadStage.Format(BasisLoadStage.SecondsKey, BasisLoadStage.SecondsText, whole.ToString(CultureInfo.InvariantCulture));
            }
            return (whole / 60L).ToString(CultureInfo.InvariantCulture) + ":" + (whole % 60L).ToString("00", CultureInfo.InvariantCulture);
        }

        public override void InitializeEvent()
        {
            Instance = this;
            if (BasisLocalCameraDriver.HasInstance)
            {
                InstanceExists();
            }
            BasisLocalCameraDriver.InstanceExists += InstanceExists;
            if (UiLook.IsNew && TextMeshPro != null && Renderer != null)
            {
                look = BasisLoadingBarLook.Create(this);
            }

            if (HasDisplay)
            {
                UpdateDisplay(CurrentPercentage, CurrentText);
            }
        }

        private void InstanceExists()
        {
            this.transform.parent = BasisLocalCameraDriver.Instance.ParentOfUI;
            this.transform.SetLocalPositionAndRotation(Position, Rotation);
            this.transform.localScale = Scale;
        }

        public override void DestroyEvent()
        {
            look?.Dispose();
            look = null;
        }

        public void OnDestroy()
        {
            BasisLocalCameraDriver.InstanceExists -= InstanceExists;
            look?.Dispose();
            look = null;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private static void StartExpirySweep()
        {
            if (expirySweepCoroutine != null && expirySweepHost != null && expirySweepHost.isActiveAndEnabled)
            {
                return;
            }

            MonoBehaviour host = BasisDeviceManagement.Instance != null ? BasisDeviceManagement.Instance : (MonoBehaviour)Instance;
            if (host == null || !host.isActiveAndEnabled)
            {
                expirySweepCoroutine = null;
                expirySweepHost = null;
                return;
            }

            expirySweepHost = host;
            expirySweepCoroutine = host.StartCoroutine(ExpirySweep());
        }

        private static void StopExpirySweep()
        {
            if (expirySweepCoroutine != null && expirySweepHost != null)
            {
                expirySweepHost.StopCoroutine(expirySweepCoroutine);
            }
            expirySweepCoroutine = null;
            expirySweepHost = null;
        }

        private static System.Collections.IEnumerator ExpirySweep()
        {
            while (loadingOperations.Count > 0)
            {
                yield return expirySweepInterval;
                bool removed = false;
                for (int Index = loadingOperations.Count - 1; Index >= 0; Index--)
                {
                    if (Time.time >= loadingOperations[Index].ExpiresAt)
                    {
                        loadingOperations.RemoveAt(Index);
                        removed = true;
                    }
                }
                if (!removed)
                {
                    RefreshCurrentText();
                    continue;
                }
                if (loadingOperations.Count > 0)
                {
                    ProcessQueue();
                }
                else
                {
                    CloseLoadingBarNow();
                    yield break;
                }
            }
            expirySweepCoroutine = null;
            expirySweepHost = null;
        }
    }
}
