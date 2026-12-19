using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Tenants;

/// <summary>Empresa cliente del SaaS. Sus datos quedan aislados de las demás empresas.</summary>
public sealed class Tenant : AggregateRoot, IAuditable
{
    public const string ZonaHorariaPorDefecto = "America/Bogota";
    public const string MonedaPorDefecto = "COP";

    public string NombreComercial { get; private set; } = null!;
    public string? RazonSocial { get; private set; }
    public string? Nit { get; private set; }
    public Guid PlanId { get; private set; }
    public Guid PlantillaIndustriaId { get; private set; }
    public EstadoTenant Estado { get; private set; }
    public string? EmailContacto { get; private set; }
    public string? TelefonoContacto { get; private set; }
    public string ZonaHoraria { get; private set; } = ZonaHorariaPorDefecto;
    public string Moneda { get; private set; } = MonedaPorDefecto;
    public DateOnly? FechaVencimientoPlan { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    private Tenant() { }

    public static Tenant Crear(
        string nombreComercial, Guid planId, Guid plantillaIndustriaId, DateTimeOffset ahora,
        string? razonSocial = null, string? nit = null, string? emailContacto = null,
        string? telefonoContacto = null, string? zonaHoraria = null)
    {
        if (string.IsNullOrWhiteSpace(nombreComercial)) throw new DomainException("El nombre comercial es obligatorio.");
        if (planId == Guid.Empty) throw new DomainException("La empresa debe tener un plan.");
        if (plantillaIndustriaId == Guid.Empty) throw new DomainException("La empresa debe tener una plantilla de industria.");

        var tenant = new Tenant
        {
            NombreComercial = nombreComercial.Trim(),
            RazonSocial = Limpiar(razonSocial),
            Nit = Limpiar(nit),
            PlanId = planId,
            PlantillaIndustriaId = plantillaIndustriaId,
            Estado = EstadoTenant.Activo,
            EmailContacto = Limpiar(emailContacto)?.ToLowerInvariant(),
            TelefonoContacto = Limpiar(telefonoContacto),
            ZonaHoraria = Limpiar(zonaHoraria) ?? ZonaHorariaPorDefecto,
            CreadoEn = ahora,
        };
        tenant.Raise(new TenantCreado(tenant.Id, tenant.NombreComercial, ahora));
        return tenant;
    }

    /// <summary>Bloquea el acceso de la empresa conservando sus datos (RF-PLT-03).</summary>
    public void Suspender(DateTimeOffset ahora)
    {
        if (Estado == EstadoTenant.Cancelado) throw new DomainException("No se puede suspender una empresa cancelada.");
        if (Estado == EstadoTenant.Suspendido) return;

        Estado = EstadoTenant.Suspendido;
        ActualizadoEn = ahora;
        Raise(new TenantSuspendido(Id, ahora));
    }

    public void Reactivar(DateTimeOffset ahora)
    {
        if (Estado == EstadoTenant.Cancelado) throw new DomainException("No se puede reactivar una empresa cancelada.");
        if (Estado == EstadoTenant.Activo) return;

        Estado = EstadoTenant.Activo;
        ActualizadoEn = ahora;
        Raise(new TenantReactivado(Id, ahora));
    }

    private static string? Limpiar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
