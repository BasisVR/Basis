// The other players' answers to "do you want my menu?" (PacketSee), so that the menu is only sent to the players who want it. A player answers once when it joins (or when it hears
// that we joined) and again when its setting changes; the answer is kept until that player leaves. No Unity types.
namespace HVR.Freehand.Internal
{
    internal sealed class FreehandPeers
    {
        private int[] _playerId = new int[16];       // the players that told us whether they want our menu, and their answer (1 / 0)
        private byte[] _wants = new byte[16];
        private int _count;
        private ushort[] _listeners = new ushort[0];  // the players whose answer is 1, exactly as many as there are (the recipients of a packet)
        private bool _listenersStale;

        // A player said whether they want our menu. Returns true when somebody who did not want it before now does (the menu is then sent again at once).
        internal bool Heard(int playerId, int see)
        {
            byte want = (byte)(see == 0 ? 0 : 1);
            int at = Find(playerId);
            if (at < 0)
            {
                if (_count == _playerId.Length)
                {
                    System.Array.Resize(ref _playerId, _count * 2);
                    System.Array.Resize(ref _wants, _count * 2);
                }
                at = _count++;
                _playerId[at] = playerId;
                _wants[at] = 0;
            }
            bool wasOn = _wants[at] == 1;
            if (_wants[at] != want) _listenersStale = true;
            _wants[at] = want;
            return want == 1 && !wasOn;
        }

        // The player left.
        internal void Forget(int playerId)
        {
            int at = Find(playerId);
            if (at < 0) return;
            _count--;
            _playerId[at] = _playerId[_count];
            _wants[at] = _wants[_count];
            _listenersStale = true;
        }

        // This player left the server: the answers belonged to it.
        internal void Clear()
        {
            _count = 0;
            _listenersStale = true;
        }

        internal bool AnyoneListening
        {
            get { return Listeners().Length > 0; }
        }

        // The players who want our menu (the same array until the answers change).
        internal ushort[] Listeners()
        {
            if (!_listenersStale) return _listeners;
            _listenersStale = false;
            int n = 0;
            for (int i = 0; i < _count; i++) if (_wants[i] == 1) n++;
            _listeners = new ushort[n];
            n = 0;
            for (int i = 0; i < _count; i++) if (_wants[i] == 1) _listeners[n++] = (ushort)_playerId[i];
            return _listeners;
        }

        private int Find(int playerId)
        {
            for (int i = 0; i < _count; i++) if (_playerId[i] == playerId) return i;
            return -1;
        }
    }
}
