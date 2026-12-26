using System;
using System.Buffers;

namespace Basis.Scripts.Networking
{
    /// <summary>
    /// Copies of the messages a direct link took and may not have handed over yet, oldest first. They are relayed when
    /// the link ends. An ordered channel reports a message once the other side holds it, but holds it back until everything
    /// sent before has come too, so a copy goes only when all older ones are reported as well. A message sent without a copy has
    /// its place in that order all the same: what was sent after it waits for it. <see cref="Gate"/> is held around a send, and around the relay together with the state change that
    /// ends the link, so nothing sent afterwards can overtake what is relayed. Delivery reports arrive on the transport's
    /// thread, possibly after the message was relayed.
    /// </summary>
    public sealed class BasisP2PUndelivered
    {
        public const int DefaultMaxBytes = 16 * 1024 * 1024;

        public sealed class Entry
        {
            internal BasisP2PUndelivered Owner;
            internal Entry Next;
            internal bool Arrived;
            internal byte[] Data;
            internal int Length;
        }

        public readonly object Gate = new object();
        private readonly int maxBytes;
        private Entry first, last;

        public int Count { get; private set; }
        public int Bytes { get; private set; }

        public BasisP2PUndelivered(int maxBytes = DefaultMaxBytes)
        {
            this.maxBytes = maxBytes;
        }

        /// <summary>Takes the next message sent and keeps a copy of <paramref name="data"/>; none when that is null or the limit is reached.</summary>
        public Entry Add(byte[] data, int length)
        {
            lock (Gate)
            {
                Entry entry = new Entry { Owner = this };
                if (data != null && Bytes + length <= maxBytes)
                {
                    entry.Data = ArrayPool<byte>.Shared.Rent(length);
                    entry.Length = length;
                    Buffer.BlockCopy(data, 0, entry.Data, 0, length);
                    Bytes += length;
                }
                if (last == null)
                {
                    first = entry;
                }
                else
                {
                    last.Next = entry;
                }
                last = entry;
                Count++;
                return entry;
            }
        }

        public static void Delivered(object token)
        {
            if (token is Entry entry)
            {
                lock (entry.Owner.Gate)
                {
                    entry.Arrived = true;
                    entry.Owner.RemoveArrived();
                }
            }
        }

        /// <summary>Hands every copy to <paramref name="relay"/> in the order sent. The buffer is only valid during the call.</summary>
        public void Relay(Action<byte[], int> relay)
        {
            lock (Gate)
            {
                while (first != null)
                {
                    Entry entry = first;
                    try
                    {
                        if (entry.Data != null)
                        {
                            relay(entry.Data, entry.Length);
                        }
                    }
                    finally
                    {
                        RemoveFirst();
                    }
                }
            }
        }

        public void Clear()
        {
            lock (Gate)
            {
                while (first != null)
                {
                    RemoveFirst();
                }
            }
        }

        private void RemoveArrived()
        {
            while (first != null && first.Arrived)
            {
                RemoveFirst();
            }
        }

        private void RemoveFirst()
        {
            Entry entry = first;
            first = entry.Next;
            if (first == null)
            {
                last = null;
            }
            Count--;
            Bytes -= entry.Length;
            if (entry.Data != null)
            {
                ArrayPool<byte>.Shared.Return(entry.Data);
                entry.Data = null;
            }
            entry.Next = null;
        }
    }
}
