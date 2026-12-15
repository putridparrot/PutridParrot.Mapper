using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace PutridParrot.Mapper.Generators;

// The incremental pipeline caches on value equality, so nothing flowing out of the
// transform step may hold symbols or semantic models (which pin the Compilation).

internal sealed record MapperResult(string HintName, string? Source, EquatableArray<DiagnosticInfo> Diagnostics);

/// <summary>
/// Generated members for one intercepted call site (CreateMap or Map). <see cref="Code"/> uses
/// <see cref="ProfileMapEmitter.SitePlaceholder"/> in member names; it's replaced by the site's index when combined.
/// </summary>
internal sealed record SiteResult(string? Code, EquatableArray<DiagnosticInfo> Diagnostics);

/// <remarks>
/// Keeps the real source <see cref="Location"/> rather than a file path and span: only diagnostics located in
/// the compilation's syntax trees honour #pragma warning disable. Unchanged files keep the same SyntaxTree
/// instance across compilations, so the location still compares equal and caching isn't affected.
/// </remarks>
internal sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, Location? Location, EquatableArray<string> MessageArgs)
{
    public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location? location, params string[] messageArgs) =>
        new(descriptor, location, new EquatableArray<string>(messageArgs));

    public Diagnostic ToDiagnostic() =>
        Diagnostic.Create(Descriptor, Location, MessageArgs.Select(a => (object)a).ToArray());
}

internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
    where T : IEquatable<T>
{
    private readonly T[]? _items;

    public EquatableArray(T[] items) => _items = items;

    public int Length => _items?.Length ?? 0;

    public bool Equals(EquatableArray<T> other)
    {
        var a = _items ?? Array.Empty<T>();
        var b = other._items ?? Array.Empty<T>();
        if (a.Length != b.Length)
            return false;

        for (var i = 0; i < a.Length; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(a[i], b[i]))
                return false;
        }
        return true;
    }

    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var item in _items ?? Array.Empty<T>())
            hash = hash * 31 + (item?.GetHashCode() ?? 0);
        return hash;
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_items ?? Array.Empty<T>())).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
