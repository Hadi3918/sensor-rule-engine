using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Entities;

/// <summary>An object defined by its identity rather than by its attribute values.</summary>
/// <typeparam name="TId">The identity type, a value object.</typeparam>
public interface IEntity<out TId>
{
    TId Id { get; }
}