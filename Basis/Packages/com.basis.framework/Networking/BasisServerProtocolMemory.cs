using Basis.Network.Core;
using Basis.Scripts.Common;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Basis.Scripts.Networking
{
    /// <summary>
    /// The network protocol each older server named when it refused this client, by the address and port typed for it, so
    /// the next join asks for that protocol at once instead of being refused first (a refused connect, a wait for the
    /// reboot and a second connect, on every join). Only servers that need a fallback are kept
    /// (<see cref="BasisNetworkVersion.TryGetFallback"/>); a server that takes this client's own protocol is forgotten.
    /// What is kept is checked on every join: a server that moved to another protocol refuses the remembered one and names
    /// its own (one corrected retry, <see cref="TryGetCorrection"/>), and a protocol-59 server that takes a remembered 58
    /// sends a lock state ending with AvatarShareRequestsLocked (<see cref="NoteServerSentShareRequestLock"/>), so the next
    /// join speaks this client's own.
    /// </summary>
    public static class BasisServerProtocolMemory
    {
        public const string FileName = "server-protocols.txt";

        private static Dictionary<string, ushort> _entries;

        /// <summary>The address and port of the join in progress, and whether it speaks a remembered protocol.</summary>
        public static string LastHost { get; private set; }
        public static ushort LastPort { get; private set; }
        public static bool SpeaksRemembered { get; private set; }

        /// <summary>The entry's key, or null for an address that cannot be one.</summary>
        public static string Key(string host, ushort port)
        {
            string trimmed = (host ?? string.Empty).Trim().ToLowerInvariant();
            if (trimmed.Length == 0 || trimmed.IndexOfAny(new[] { '=', '\r', '\n' }) >= 0)
            {
                return null;
            }
            return trimmed + ":" + port.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The server's remembered protocol, or 0.</summary>
        public static ushort Remembered(string host, ushort port)
        {
            string key = Key(host, port);
            return key != null && Entries.TryGetValue(key, out ushort version) ? version : (ushort)0;
        }

        /// <summary>
        /// A join is starting: what it speaks first. A join that already asks for an older protocol (a retry) keeps it;
        /// otherwise a remembered server gets its fallback.
        /// </summary>
        public static void BeginJoin(string host, ushort port, ref bool legacyLogin, ref ushort protocolVersion)
        {
            LastHost = host;
            LastPort = port;
            SpeaksRemembered = false;
            if (legacyLogin || protocolVersion != 0)
            {
                return;
            }
            ushort remembered = Remembered(host, port);
            if (remembered != 0 && BasisNetworkVersion.TryGetFallback(remembered, out bool rememberedLegacy, out ushort rememberedProtocol))
            {
                legacyLogin = rememberedLegacy;
                protocolVersion = rememberedProtocol;
                SpeaksRemembered = true;
                string speaks = rememberedLegacy ? "its older login" : $"v{rememberedProtocol}";
                if (BasisNetworkVersion.SendsUnlockPasswords(rememberedLegacy, rememberedProtocol))
                {
                    BasisDebug.LogWarning($"{host}:{port} was on network protocol v{remembered}; connecting with {speaks}, which shares unlock passwords the old way.", BasisDebug.LogTag.Networking);
                }
                else
                {
                    BasisDebug.Log($"{host}:{port} was on network protocol v{remembered}; connecting with {speaks}.", BasisDebug.LogTag.Networking);
                }
            }
        }

        /// <summary>The server named its protocol (a version mismatch): kept when it needs a fallback, else forgotten.</summary>
        public static void NoteServerVersion(ushort serverVersion)
        {
            string key = Key(LastHost, LastPort);
            if (key == null)
            {
                return;
            }
            if (BasisNetworkVersion.TryGetFallback(serverVersion, out _, out _))
            {
                if (Entries.TryGetValue(key, out ushort kept) && kept == serverVersion)
                {
                    return;
                }
                Entries[key] = serverVersion;
                Save();
            }
            else
            {
                Forget();
            }
        }

        /// <summary>
        /// A join that spoke a remembered protocol was refused naming another: the same target is tried once more speaking
        /// what the server named (this client's own protocol for a server on it). Clears the remembered flag, so a corrected
        /// attempt is never corrected again.
        /// </summary>
        public static bool TryGetCorrection(ushort serverVersion, bool attemptLegacy, ushort attemptProtocol, out bool legacyLogin, out ushort protocolVersion)
        {
            bool remembered = SpeaksRemembered;
            SpeaksRemembered = false;
            legacyLogin = false;
            protocolVersion = 0;
            if (!remembered)
            {
                return false;
            }
            if (!BasisNetworkVersion.TryGetFallback(serverVersion, out legacyLogin, out protocolVersion) && serverVersion != BasisNetworkVersion.ServerVersion)
            {
                return false;
            }
            ushort attemptWire = attemptLegacy ? BasisNetworkVersion.LegacyLoginVersion : attemptProtocol != 0 ? attemptProtocol : BasisNetworkVersion.ServerVersion;
            ushort correctionWire = legacyLogin ? BasisNetworkVersion.LegacyLoginVersion : protocolVersion != 0 ? protocolVersion : BasisNetworkVersion.ServerVersion;
            return legacyLogin != attemptLegacy || correctionWire != attemptWire;
        }

        /// <summary>The session joined on this client's own protocol: the next join speaks it.</summary>
        public static void NoteJoined(bool legacyLogin, ushort protocolVersion)
        {
            if (!legacyLogin && (protocolVersion == 0 || protocolVersion == BasisNetworkVersion.ServerVersion))
            {
                Forget();
            }
        }

        /// <summary>
        /// The lock state carried AvatarShareRequestsLocked, which protocol 59 added: a server joined with a remembered older
        /// protocol is on 59 or newer now, so the next join speaks this client's own.
        /// </summary>
        public static void NoteServerSentShareRequestLock(ushort sessionProtocol)
        {
            if (sessionProtocol == 0 || sessionProtocol >= BasisNetworkVersion.ShareAskVersion || Remembered(LastHost, LastPort) == 0)
            {
                return;
            }
            BasisDebug.Log($"{LastHost}:{LastPort} is on network protocol v{BasisNetworkVersion.ShareAskVersion} or newer now; its next join speaks v{BasisNetworkVersion.ServerVersion}.", BasisDebug.LogTag.Networking);
            Forget();
        }

        private static void Forget()
        {
            string key = Key(LastHost, LastPort);
            if (key != null && Entries.Remove(key))
            {
                Save();
            }
        }

        private static Dictionary<string, ushort> Entries => _entries ??= Parse(BasisDataStore.LoadString(FileName, string.Empty));

        internal static Dictionary<string, ushort> Parse(string text)
        {
            var entries = new Dictionary<string, ushort>(StringComparer.Ordinal);
            foreach (string raw in (text ?? string.Empty).Split('\n'))
            {
                string line = raw.Trim();
                int equals = line.LastIndexOf('=');
                if (equals > 0 && ushort.TryParse(line.Substring(equals + 1), NumberStyles.None, CultureInfo.InvariantCulture, out ushort version)
                    && BasisNetworkVersion.TryGetFallback(version, out _, out _))
                {
                    entries[line.Substring(0, equals)] = version;
                }
            }
            return entries;
        }

        private static void Save()
        {
            var text = new StringBuilder();
            foreach (var entry in Entries.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                text.Append(entry.Key).Append('=').Append(entry.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            BasisDataStore.SaveString(text.ToString(), FileName);
        }
    }
}
