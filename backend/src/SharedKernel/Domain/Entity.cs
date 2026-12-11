namespace Inventario.SharedKernel.Domain;

/// <summary>
/// Entidad base. El Id es un UUIDv7 (ordenable por fecha de creación) generado en la aplicación.
/// Dos entidades son iguales si tienen el mismo tipo y el mismo Id.
/// </summary>
public abstract class Entity : IEquatable<Entity>
{
    public Guid Id { get; protected init; } = Guid.CreateVersion7();

    public bool Equals(Entity? other) =>
        other is not null && other.GetType() == GetType() && other.Id == Id;

    public override bool Equals(object? obj) => Equals(obj as Entity);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    public static bool operator ==(Entity? left, Entity? right) => Equals(left, right);

    public static bool operator !=(Entity? left, Entity? right) => !Equals(left, right);
}
