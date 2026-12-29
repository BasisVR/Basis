using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Network.Core;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Basis.Scripts.Networking
{
    public sealed class ServerDirectoryEntry
    {
        public string Id;
        public string SourceId;
        public string DisplayName;
        public string Description;
        public string Password;
        public bool HasPassword;
        public ConnectionTarget Target;
        public bool CanEdit;
        public bool CanRemove;
        public bool CanAutoConnect = true;
        public string AddressLabel;
        public Func<string, Task> Join;
        /// <summary>What the source itself knows about who is in there; less than zero is unknown. A server's own answer wins.</summary>
        public int Players = -1, MaxPlayers = -1;
        /// <summary>The source vouches for it: it is not shown as offline when it does not answer.</summary>
        public bool Listed;
        /// <summary>Set when it can be seen but not joined, in words for the player.</summary>
        public string BlockedReason;
    }

    public interface IServerDirectorySource
    {
        string SourceId { get; }
        string DisplayName { get; }
        bool SupportsAdd { get; }
        Task<IReadOnlyList<ServerDirectoryEntry>> ListAsync(CancellationToken ct);
        Task RefreshAsync(CancellationToken ct);
        event Action SourceChanged;
    }

    /// <summary>One button a source adds to the Servers panel while only its servers are shown. Dialogs go on the panel it is given.</summary>
    public sealed class ServerSourceAction
    {
        public string Id, Title, Tooltip, IconAddress, DisabledReason;
        public bool Enabled = true;
        /// <summary>Has to be pressed on purpose, for what cannot be undone.</summary>
        public bool ExactClick;
        /// <summary>Also there while every server is shown, for what the player may want at any moment.</summary>
        public bool Always;
        public Action<BasisMenuPanel> Run;
    }

    /// <summary>
    /// A source with a status line and buttons of its own. The Servers panel always has a button that shows only its servers;
    /// a plain <see cref="IServerDirectorySource"/> gets that button while it lists something.
    /// </summary>
    public interface IServerDirectorySourceView : IServerDirectorySource
    {
        string IconAddress { get; }
        string Tooltip { get; }
        /// <summary>A line above the list: what the source is doing or why it has nothing. Empty for none.</summary>
        string StatusTitle { get; }
        string StatusText { get; }
        /// <summary>Shown in place of the list while it is empty.</summary>
        string EmptyText { get; }
        /// <summary>The player asked for this source alone, or pressed Refresh while it is shown. The first moment a service may be started.</summary>
        void Opened();
        void GetActions(List<ServerSourceAction> actions);
        /// <summary>The status or the actions changed. Main thread.</summary>
        event Action ViewChanged;
    }

    [AutoStaticsCleanup]
    public static partial class BasisServerDirectoryRegistry
    {
        private static readonly List<IServerDirectorySource> _sources = new List<IServerDirectorySource>();
        [NoAutoStaticsCleanup] private static readonly object _lock = new object();

        public static event Action SourcesChanged;

        public static void Register(IServerDirectorySource source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (string.IsNullOrEmpty(source.SourceId)) throw new ArgumentException("SourceId is required", nameof(source));

            lock (_lock)
            {
                foreach (IServerDirectorySource s in _sources)
                {
                    if (string.Equals(s.SourceId, source.SourceId, StringComparison.OrdinalIgnoreCase)) return;
                }
                _sources.Add(source);
            }
            try { SourcesChanged?.Invoke(); }
            catch (Exception ex) { BasisDebug.LogError($"SourcesChanged handler threw: {ex.Message}"); }
        }

        public static void Unregister(string sourceId)
        {
            if (string.IsNullOrEmpty(sourceId))
            {
                return;
            }

            bool removed = false;
            lock (_lock)
            {
                for (int i = _sources.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_sources[i].SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                    {
                        _sources.RemoveAt(i);
                        removed = true;
                    }
                }
            }
            if (!removed)
            {
                return;
            }

            try { SourcesChanged?.Invoke(); }
            catch (Exception ex) { BasisDebug.LogError($"SourcesChanged handler threw: {ex.Message}"); }
        }

        public static IReadOnlyList<IServerDirectorySource> Sources
        {
            get { lock (_lock) return _sources.ToArray(); }
        }

        public static IServerDirectorySource Get(string sourceId)
        {
            if (string.IsNullOrEmpty(sourceId)) return null;
            lock (_lock)
            {
                foreach (IServerDirectorySource s in _sources)
                {
                    if (string.Equals(s.SourceId, sourceId, StringComparison.OrdinalIgnoreCase)) return s;
                }
            }
            return null;
        }
    }
}
