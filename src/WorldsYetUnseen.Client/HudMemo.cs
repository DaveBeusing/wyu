namespace WorldsYetUnseen.Client;

/// <summary>Keeps the last value until its key changes, so an unchanged display builds no new text.</summary>
internal struct HudMemo<TKey, TValue> where TKey : IEquatable<TKey>
{
    private bool _known;
    private TKey _key;
    private TValue _value;

    internal readonly bool TryGet(TKey key, out TValue value)
    {
        value = _value;
        return _known && _key.Equals(key);
    }

    internal TValue Set(TKey key, TValue value)
    {
        (_known, _key, _value) = (true, key, value);
        return value;
    }
}
