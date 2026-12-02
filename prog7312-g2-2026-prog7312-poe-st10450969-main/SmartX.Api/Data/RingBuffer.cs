using System.Collections;

namespace SmartX.Api.Data;

// Fixed-capacity circular buffer: once full, the oldest item is overwritten.
public class RingBuffer<T> : IEnumerable<T>
{
    private readonly T[] _items;
    private int _start; // index of the oldest item
    private int _count;

    public RingBuffer(int capacity)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        _items = new T[capacity];
    }

    public int Capacity => _items.Length;
    public int Count => _count;

    public void Add(T item)
    {
        if (_count < _items.Length)
        {
            _items[(_start + _count) % _items.Length] = item;
            _count++;
        }
        else
        {
            _items[_start] = item;
            _start = (_start + 1) % _items.Length;
        }
    }

    // 0 = oldest, Count - 1 = newest
    public T this[int index]
    {
        get
        {
            if (index < 0 || index >= _count) throw new IndexOutOfRangeException();
            return _items[(_start + index) % _items.Length];
        }
    }

    public T Latest => _count == 0
        ? throw new InvalidOperationException("Buffer is empty.")
        : this[_count - 1];

    public T[] ToArray()
    {
        var result = new T[_count];
        for (int i = 0; i < _count; i++) result[i] = this[i];
        return result;
    }

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < _count; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}