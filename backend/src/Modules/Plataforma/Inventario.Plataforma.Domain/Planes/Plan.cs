using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Planes;

/// <summary>Plan comercial del SaaS (Básico, Pro...) con sus límites. Catálogo global de la plataforma.</summary>
public sealed class Plan : AggregateRoot
{
    public string Codigo { get; private set; } = null!;
    public string Nombre { get; private set; } = null!;
    public decimal PrecioMensual { get; private set; }
    public int? MaxUsuarios { get; private set; }
    public int? MaxSucursales { get; private set; }
    public int? MaxProductos { get; private set; }
    public int? MaxWhatsappMes { get; private set; }
    public bool Activo { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private Plan() { }

    public static Plan Crear(
        Guid id, string codigo, string nombre, decimal precioMensual,
        int? maxUsuarios, int? maxSucursales, int? maxProductos, int? maxWhatsappMes,
        DateTimeOffset creadoEn)
    {
        if (string.IsNullOrWhiteSpace(codigo)) throw new DomainException("El código del plan es obligatorio.");
        if (string.IsNullOrWhiteSpace(nombre)) throw new DomainException("El nombre del plan es obligatorio.");
        if (precioMensual < 0) throw new DomainException("El precio del plan no puede ser negativo.");

        return new Plan
        {
            Id = id,
            Codigo = codigo.Trim().ToUpperInvariant(),
            Nombre = nombre.Trim(),
            PrecioMensual = precioMensual,
            MaxUsuarios = maxUsuarios,
            MaxSucursales = maxSucursales,
            MaxProductos = maxProductos,
            MaxWhatsappMes = maxWhatsappMes,
            Activo = true,
            CreadoEn = creadoEn,
        };
    }
}
