using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PutridParrot.Mapper
{
    /// <summary>
    /// Records the objects already mapped during one call to a mapper declared with
    /// <c>[Mapper(PreserveReferences = true)]</c>. Used by generated code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public sealed class ReferenceTracker
    {
        private readonly Dictionary<Key, object> _mapped = new(KeyComparer.Instance);

        public bool TryGet<TTarget>(object source, out TTarget target)
        {
            if (_mapped.TryGetValue(new Key(source, typeof(TTarget)), out var existing))
            {
                target = (TTarget)existing;
                return true;
            }

            target = default!;
            return false;
        }

        public void Add<TTarget>(object source, TTarget target) =>
            _mapped[new Key(source, typeof(TTarget))] = target!;

        // One source object may legitimately be mapped to several target types
        private readonly struct Key
        {
            public Key(object source, Type targetType)
            {
                Source = source;
                TargetType = targetType;
            }

            public object Source { get; }
            public Type TargetType { get; }
        }

        // Identity, not Equals: records and value-like classes must not be merged
        private sealed class KeyComparer : IEqualityComparer<Key>
        {
            public static readonly KeyComparer Instance = new();

            public bool Equals(Key x, Key y) => ReferenceEquals(x.Source, y.Source) && x.TargetType == y.TargetType;

            public int GetHashCode(Key key) => RuntimeHelpers.GetHashCode(key.Source) * 31 + key.TargetType.GetHashCode();
        }
    }
}
