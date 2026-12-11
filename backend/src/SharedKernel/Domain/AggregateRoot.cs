namespace Inventario.SharedKernel.Domain;

/// <summary>
/// Raíz de agregado: el único punto de entrada para modificar su conjunto de entidades.
/// Acumula eventos de dominio que se publican después de guardar los cambios.
/// </summary>
public abstract class AggregateRoot : Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}
