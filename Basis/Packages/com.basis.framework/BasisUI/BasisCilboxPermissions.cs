using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.BasisSdk.Players;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Basis.BasisUI
{
    [AutoStaticsCleanup]
    public static partial class BasisCilboxPermissions
    {
        private const string FileName = "cilboxPermissions.json";
        private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";
        private const int MaxCalls = 256;

        [Serializable]
        public class Call
        {
            public string Item;
            public string Where;
            public string Code;
        }

        [Serializable]
        public class Approval
        {
            public string ContentHash;
            public string ContentName;
            public string ContentKind;
            public string ContentId;
            public List<string> Items = new List<string>();
            public List<string> Blocked = new List<string>();
            public List<Call> Calls = new List<Call>();
            public string OwnerName;
            public string OwnerUUID;
            public bool OwnerYours;
            public string ApprovedByName;
            public string ApprovedByUUID;
            public string WorldName;
            public string Server;
            public string RequestedUtc;
            public string ApprovedUtc;
            [NonSerialized] public bool Remembered;

            public List<BasisCilboxPermissionText.Use> Uses()
            {
                List<BasisCilboxPermissionText.Use> uses = new List<BasisCilboxPermissionText.Use>(Calls?.Count ?? 0);
                if (Calls == null) return uses;
                foreach (Call call in Calls)
                {
                    if (call != null) uses.Add(new BasisCilboxPermissionText.Use(call.Item, call.Where, call.Code));
                }
                return uses;
            }
        }

        public static string Now() => DateTime.UtcNow.ToString(TimeFormat);

        [Serializable]
        private class SavedApprovals
        {
            public List<Approval> approvals = new List<Approval>();
        }

        private static List<Approval> remembered;
        private static readonly Dictionary<string, Approval> session = new Dictionary<string, Approval>(StringComparer.Ordinal);
        private static readonly HashSet<string> declined = new HashSet<string>(StringComparer.Ordinal);

        public static event Action OnChanged;
        public static event Action<string> OnRevoked;
        public static event Action OnUntrustedDisabled;

        private static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static bool UntrustedAllowed => BasisSettingsDefaults.AllowUntrustedScriptPermissions.RawValue;

        private const string SaveItemPrefix = "Method:Basis.Shims.BasisSaveShim.";

        // Asked for even with untrusted permissions off: saves stay inside the content's own sandboxed store.
        public static bool AlwaysAskable(string item)
        {
            return item != null && item.StartsWith(SaveItemPrefix, StringComparison.Ordinal);
        }

        public static bool Permitted(string item) => UntrustedAllowed || AlwaysAskable(item);

        public static bool CanAsk(IReadOnlyList<string> items)
        {
            if (UntrustedAllowed)
            {
                return true;
            }
            if (items == null || items.Count == 0)
            {
                return false;
            }
            for (int i = 0; i < items.Count; i++)
            {
                if (!AlwaysAskable(items[i]))
                {
                    return false;
                }
            }
            return true;
        }

        public static void UntrustedChanged(bool allowed)
        {
            if (!allowed) OnUntrustedDisabled?.Invoke();
        }

        private static void EnsureLoaded()
        {
            if (remembered != null) return;
            remembered = new List<Approval>();
            if (!File.Exists(FilePath)) return;
            try
            {
                SavedApprovals data = JsonUtility.FromJson<SavedApprovals>(File.ReadAllText(FilePath));
                if (data?.approvals == null) return;
                foreach (Approval approval in data.approvals)
                {
                    if (approval == null || string.IsNullOrEmpty(approval.ContentHash) || approval.Items == null || IndexOf(remembered, approval.ContentHash) >= 0) continue;
                    approval.Remembered = true;
                    remembered.Add(approval);
                }
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"[BasisCilboxPermissions] Failed to load {FilePath}: {e.Message}");
            }
        }

        private static void Save()
        {
            try
            {
                SavedApprovals data = new SavedApprovals();
                data.approvals.AddRange(remembered);
                Basis.Scripts.Common.BasisDataStore.WriteAllTextAtomic(FilePath, JsonUtility.ToJson(data, true));
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"[BasisCilboxPermissions] Failed to save {FilePath}: {e.Message}");
            }
        }

        public static Approval Find(string contentHash)
        {
            if (string.IsNullOrEmpty(contentHash)) return null;
            if (session.TryGetValue(contentHash, out Approval sessionApproval)) return sessionApproval;
            EnsureLoaded();
            int index = IndexOf(remembered, contentHash);
            return index >= 0 ? remembered[index] : null;
        }

        public static bool Covers(string contentHash, IReadOnlyCollection<string> items)
        {
            Approval approval = Find(contentHash);
            if (approval == null) return false;
            foreach (string item in items)
            {
                if (!approval.Items.Contains(item)) return false;
            }
            return true;
        }

        public static bool IsDeclined(string contentHash) => !string.IsNullOrEmpty(contentHash) && declined.Contains(contentHash);

        public static void Allow(string contentHash, string contentName, string contentKind, IEnumerable<string> items, bool remember)
        {
            Allow(new Approval { ContentHash = contentHash, ContentName = contentName, ContentKind = contentKind, Items = new List<string>(items) }, null, remember);
        }

        public static void Allow(Approval approval, IEnumerable<BasisCilboxPermissionText.Use> uses, bool remember)
        {
            string contentHash = approval?.ContentHash;
            if (string.IsNullOrEmpty(contentHash)) return;
            EnsureLoaded();
            approval.ContentName ??= string.Empty;
            approval.ContentKind ??= string.Empty;
            approval.Items ??= new List<string>();
            approval.Blocked ??= new List<string>();
            approval.Calls = new List<Call>();
            if (uses != null)
            {
                foreach (BasisCilboxPermissionText.Use use in uses)
                {
                    if (approval.Calls.Count >= MaxCalls) break;
                    approval.Calls.Add(new Call { Item = use.Item, Where = use.Where, Code = use.Code });
                }
            }
            BasisLocalPlayer local = BasisLocalPlayer.Instance;
            if (local != null)
            {
                approval.ApprovedByName = string.IsNullOrWhiteSpace(local.SafeDisplayName) ? local.DisplayName : local.SafeDisplayName;
                approval.ApprovedByUUID = local.UUID;
            }
            approval.ApprovedUtc = Now();
            if (string.IsNullOrEmpty(approval.RequestedUtc)) approval.RequestedUtc = approval.ApprovedUtc;
            approval.Remembered = remember;
            declined.Remove(contentHash);
            int index = IndexOf(remembered, contentHash);
            if (remember)
            {
                session.Remove(contentHash);
                if (index >= 0) remembered[index] = approval;
                else remembered.Add(approval);
                Save();
            }
            else
            {
                session[contentHash] = approval;
            }
            OnChanged?.Invoke();
        }

        public static void Decline(string contentHash)
        {
            if (string.IsNullOrEmpty(contentHash)) return;
            declined.Add(contentHash);
        }

        public static List<Approval> GetAll()
        {
            EnsureLoaded();
            List<Approval> all = new List<Approval>(session.Values);
            all.AddRange(remembered);
            return all;
        }

        public static void Remove(string contentHash)
        {
            if (string.IsNullOrEmpty(contentHash)) return;
            EnsureLoaded();
            bool removed = session.Remove(contentHash);
            int index = IndexOf(remembered, contentHash);
            if (index >= 0)
            {
                remembered.RemoveAt(index);
                removed = true;
                Save();
            }
            if (!removed) return;
            OnRevoked?.Invoke(contentHash);
            OnChanged?.Invoke();
        }

        public static void RemoveAll()
        {
            List<Approval> all = GetAll();
            if (all.Count == 0) return;
            session.Clear();
            remembered.Clear();
            Save();
            foreach (Approval approval in all)
            {
                OnRevoked?.Invoke(approval.ContentHash);
            }
            OnChanged?.Invoke();
        }

        private static int IndexOf(List<Approval> list, string contentHash)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].ContentHash, contentHash, StringComparison.Ordinal)) return i;
            }
            return -1;
        }
    }
}
