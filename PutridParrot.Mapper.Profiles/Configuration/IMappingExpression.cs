using System.Linq.Expressions;

namespace PutridParrot.Mapper;

public enum MemberList
{
    /// <summary>Every destination member must be mapped (unmapped members are reported as PPM002).</summary>
    Destination,
    /// <summary>Not checked by the generator; treated like <see cref="None"/>.</summary>
    Source,
    /// <summary>Unmapped members are not reported.</summary>
    None
}

/// <summary>
/// Fluent configuration for one map. The generator reads the chain at compile time, so configure each
/// map in a single chain directly on <c>CreateMap</c>, not through a stored variable.
/// </summary>
public interface IMappingExpression<TSource, TDestination>
{
    IMappingExpression<TSource, TDestination> ForMember<TMember>(
        Expression<Func<TDestination, TMember>> destinationMember,
        Action<IMemberConfigurationExpression<TSource, TDestination, TMember>> memberOptions);

    IMappingExpression<TSource, TDestination> ForMember(
        string destinationMemberName,
        Action<IMemberConfigurationExpression<TSource, TDestination, object>> memberOptions);

    /// <summary>
    /// Creates the map in the opposite direction, matching members by name and reversing simple
    /// <c>MapFrom(s => s.Member)</c> renames. Chained calls after this configure the reverse map.
    /// </summary>
    IMappingExpression<TDestination, TSource> ReverseMap();

    IMappingExpression<TSource, TDestination> ConstructUsing(Func<TSource, TDestination> constructor);

    IMappingExpression<TSource, TDestination> ConstructUsing(Func<TSource, ResolutionContext, TDestination> constructor);

    /// <summary>Replaces member mapping entirely with a conversion function.</summary>
    void ConvertUsing(Func<TSource, TDestination> converter);

    void ConvertUsing(Func<TSource, TDestination, TDestination> converter);

    void ConvertUsing(Func<TSource, TDestination, ResolutionContext, TDestination> converter);

    IMappingExpression<TSource, TDestination> BeforeMap(Action<TSource, TDestination> action);

    IMappingExpression<TSource, TDestination> BeforeMap(Action<TSource, TDestination, ResolutionContext> action);

    IMappingExpression<TSource, TDestination> AfterMap(Action<TSource, TDestination> action);

    IMappingExpression<TSource, TDestination> AfterMap(Action<TSource, TDestination, ResolutionContext> action);

    /// <summary>
    /// Tracks mapped objects within one Map call, so shared references map to one instance and cycles terminate.
    /// </summary>
    IMappingExpression<TSource, TDestination> PreserveReferences();

    /// <summary>Controls which unmapped members the generator reports (PPM002).</summary>
    IMappingExpression<TSource, TDestination> ValidateMemberList(MemberList memberList);
}

public interface IMemberConfigurationExpression<TSource, TDestination, TMember>
{
    /// <summary>
    /// Maps from a function of the source. A plain member path such as <c>s => s.Address.City</c>
    /// is generated as null-safe member access instead of a delegate call.
    /// </summary>
    void MapFrom<TResult>(Func<TSource, TResult> mapFunction);

    void MapFrom<TResult>(Func<TSource, TDestination, TResult> mapFunction);

    void MapFrom<TResult>(Func<TSource, TDestination, TMember, ResolutionContext, TResult> mapFunction);

    /// <summary>Maps from a dotted source member path such as <c>"Address.City"</c>.</summary>
    void MapFrom(string sourceMembersPath);

    void Ignore();

    /// <summary>Only map the member when the condition holds.</summary>
    void Condition(Func<TSource, bool> condition);

    void Condition(Func<TSource, TDestination, bool> condition);

    /// <summary>Only map the member when the condition holds (checked before the value is resolved).</summary>
    void PreCondition(Func<TSource, bool> condition);

    /// <summary>Value to use when the source value is null.</summary>
    void NullSubstitute(object? nullSubstitute);
}