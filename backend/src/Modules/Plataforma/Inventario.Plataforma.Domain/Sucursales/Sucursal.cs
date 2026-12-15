using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Sucursales;

/// <summary>Punto de venta o bodega de una empresa. El cliente 1 tiene una sola, pero el modelo admite varias.</summary>
public sealed class Sucursal : AggregateRoot, ITenantEntity, IAuditable
{
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public string? Direccion { get; private set; }
    public string? Ciudad { get; private set; }
    public string? Telefono { get; private set; }
    public bool EsPrincipal { get; private set; }
    public bool Activa { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private Sucursal() { }

    public static Sucursal Crear(
        Guid tenantId, string nombre, bool esPrincipal, DateTimeOffset ahora,
        string? direccion = null, string? ciudad = null, string? telefono = null)
    {
        if (tenantId == Guid.Empty) throw new DomainException("La sucursal debe pertenecer a una empresa.");
        if (string.IsNullOrWhiteSpace(nombre)) throw new DomainException("El nombre de la sucursal es obligatorio.");

        return new Sucursal
        {
            TenantId = tenantId,
            Nombre = nombre.Trim(),
            Direccion = direccion?.Trim(),
            Ciudad = ciudad?.Trim(),
            Telefono = telefono?.Trim(),
            EsPrincipal = esPrincipal,
            Activa = true,
            CreadoEn = ahora,
        };
    }

    /// <summary>La sucursal principal se crea con la empresa y no se puede desactivar.</summary>
    public void Desactivar()
    {
        if (EsPrincipal) throw new DomainException("La sucursal principal no se puede desactivar.");
        Activa = false;
    }

    public void Activar() => Activa = true;
}
