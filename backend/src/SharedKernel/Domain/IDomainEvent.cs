namespace Inventario.SharedKernel.Domain;

/// <summary>Algo que pasó en el dominio y que otros módulos pueden necesitar saber (ej. VentaRegistrada).</summary>
public interface IDomainEvent
{
    DateTimeOffset OcurridoEn { get; }
}
