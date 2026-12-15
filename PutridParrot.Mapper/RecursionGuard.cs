using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PutridParrot.Mapper;

/// <summary>
/// Turns runaway recursion (a cyclic object graph mapped without reference tracking) into an exception.
/// A real stack overflow can't be caught and ends the process. Used by generated code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class RecursionGuard
{
    public static void Check<TSource, TDestination>()
    {
#if NET
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw TooDeep(typeof(TSource), typeof(TDestination));
#else
        try
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
        }
        catch (InsufficientExecutionStackException)
        {
            throw TooDeep(typeof(TSource), typeof(TDestination));
        }
#endif
    }

    private static MappingException TooDeep(Type sourceType, Type destinationType) =>
        new($"The object graph is cyclic or too deeply nested to map from {sourceType} to {destinationType}. " +
            "If it contains cycles, configure PreserveReferences() on the maps involved, or [Mapper(PreserveReferences = true)].",
            sourceType, destinationType);
}
