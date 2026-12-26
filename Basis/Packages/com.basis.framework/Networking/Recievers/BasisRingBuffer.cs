using System;
using UnityEngine;


/// <summary>
/// Main-thread-only bounded FIFO. When full, Enqueue overwrites the oldest.
/// </summary>
public sealed class BasisRingBuffer<T>
{
    private readonly T[] _data;
    private int _head; // index of oldest
    private int _tail; // index after newest
    private int _count;

    public int Count => _count;
    public int Capacity => _data.Length;

    public BasisRingBuffer(int capacity)
    {
        _data = new T[Mathf.Max(1, capacity)];
        _head = 0;
        _tail = 0;
        _count = 0;
    }

    /// <summary>
    /// Enqueues item. If full, overwrites the oldest element and calls onOverwrite(oldest).
    /// </summary>
    public void EnqueueOverwriteOldest(T item, Action<T> onOverwrite = null)
    {
        if (_count == _data.Length)
        {
            // Full: overwrite at tail (which equals head when full in this layout after wrap),
            // then advance head as well (oldest is dropped).
            onOverwrite?.Invoke(_data[_tail]);

            _data[_tail] = item;
            _tail = (_tail + 1) % _data.Length;
            _head = _tail; // oldest moved forward by one
        }
        else
        {
            _data[_tail] = item;
            _tail = (_tail + 1) % _data.Length;
            _count++;
        }
    }

    /// <summary>The element <paramref name="index"/> places after the oldest.</summary>
    public T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            return _data[(_head + index) % _data.Length];
        }
    }

    /// <summary>Puts an item <paramref name="index"/> places after the oldest and moves the newer ones back. Throws when full.</summary>
    public void Insert(int index, T item)
    {
        if ((uint)index > (uint)_count || _count == _data.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }
        for (int i = _count; i > index; i--)
        {
            _data[(_head + i) % _data.Length] = _data[(_head + i - 1) % _data.Length];
        }
        _data[(_head + index) % _data.Length] = item;
        _tail = (_tail + 1) % _data.Length;
        _count++;
    }

    /// <summary>Returns the oldest element without removing it. False if empty.</summary>
    public bool TryPeekOldest(out T item)
    {
        if (_count == 0)
        {
            item = default;
            return false;
        }
        item = _data[_head];
        return true;
    }

    public bool TryDequeueOldest(out T item)
    {
        if (_count == 0)
        {
            item = default;
            return false;
        }

        item = _data[_head];
        _data[_head] = default;

        _head = (_head + 1) % _data.Length;
        _count--;
        return true;
    }
}
