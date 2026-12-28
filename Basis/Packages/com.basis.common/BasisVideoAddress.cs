using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;

namespace Basis.Scripts.Common
{
    /// <summary>
    /// Gives an engine video player an address of content once the address has been checked.
    /// Play and prepare requests made meanwhile are kept.
    /// </summary>
    public static class BasisVideoAddress
    {
        private sealed class Request
        {
            public string Url;
            public bool Play;
            public bool Prepare;
            /// <summary>The player would have started by itself with its saved address.</summary>
            public bool Start;
        }

        private static readonly ConditionalWeakTable<VideoPlayer, Request> requests = new ConditionalWeakTable<VideoPlayer, Request>();
        private static int waiting;

        /// <summary>The address that is being checked, or null.</summary>
        public static string Waiting(VideoPlayer player)
        {
            return !ReferenceEquals(player, null) && requests.TryGetValue(player, out Request request) ? request.Url : null;
        }

        /// <summary>Checks the address saved in a player of content before the player can use it.</summary>
        public static void CheckSaved(VideoPlayer player)
        {
            string url = player.url;
            if (string.IsNullOrEmpty(url))
            {
                return;
            }
            player.url = string.Empty;
            if (player.source == VideoSource.Url)
            {
                Open(player, url, new Request { Url = url, Start = player.playOnAwake });
            }
        }

        /// <summary>A copy made while an address is being checked gets that address too.</summary>
        public static void Copied(GameObject original, GameObject copy)
        {
            if (waiting == 0)
            {
                return;
            }
            VideoPlayer[] from = original.GetComponentsInChildren<VideoPlayer>(true), to = copy.GetComponentsInChildren<VideoPlayer>(true);
            for (int i = 0; i < from.Length && i < to.Length; i++)
            {
                if (requests.TryGetValue(from[i], out Request request))
                {
                    Open(to[i], request.Url, new Request { Url = request.Url, Start = request.Start, Play = request.Play, Prepare = request.Prepare });
                }
            }
        }

        public static void Open(VideoPlayer player, string url)
        {
            Open(player, url, new Request { Url = url });
        }

        private static async void Open(VideoPlayer player, string url, Request request)
        {
            requests.Remove(player);
            if (!BasisUrlSecurity.IsHttpUrlAllowed(url, out string reason))
            {
                BasisDebug.LogError($"[VideoAddress] {reason}");
                return;
            }
            requests.Add(player, request);
            waiting++;
            try
            {
                reason = await BasisUrlSecurity.ValidateResolvedHostAsync(url);
            }
            finally
            {
                waiting--;
            }
            if (!requests.TryGetValue(player, out Request current) || !ReferenceEquals(current, request))
            {
                return;
            }
            requests.Remove(player);
            if (player == null)
            {
                return;
            }
            if (reason != null)
            {
                BasisDebug.LogError($"[VideoAddress] {reason}");
                return;
            }
            player.url = url;
            if (request.Prepare)
            {
                player.Prepare();
            }
            if (request.Play || (request.Start && player.isActiveAndEnabled))
            {
                player.Play();
            }
        }

        public static void Play(VideoPlayer player)
        {
            if (requests.TryGetValue(player, out Request request))
            {
                request.Play = true;
                return;
            }
            player.Play();
        }

        public static void Prepare(VideoPlayer player)
        {
            if (requests.TryGetValue(player, out Request request))
            {
                request.Prepare = true;
                return;
            }
            player.Prepare();
        }

        /// <summary>Forgets a kept play request, for a pause or a stop.</summary>
        public static void Hold(VideoPlayer player)
        {
            if (requests.TryGetValue(player, out Request request))
            {
                request.Play = false;
                request.Start = false;
            }
        }
    }
}
