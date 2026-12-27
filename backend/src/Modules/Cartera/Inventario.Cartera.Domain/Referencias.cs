using Inventario.SharedKernel.Domain;

namespace Inventario.Cartera.Domain;

// Vistas de SOLO LECTURA de tablas de otros módulos: la cartera muestra el cliente, la venta y el
// responsable, y valida la tasa de usura, sin poder modificarlos.

/// <summary>Cliente de Ventas.</summary>
public sealed class ClienteRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string TipoDocumento { get; private set; } = null!;
    public string NumeroDocumento { get; private set; } = null!;
    public string Nombre { get; private set; } = null!;
    public string? Telefono { get; private set; }
    public string? Whatsapp { get; private set; }
    public bool AutorizaWhatsapp { get; private set; }
    public bool AutorizaLlamada { get; private set; }
    public bool AutorizaEmail { get; private set; }
    public bool CreditoHabilitado { get; private set; }
    public decimal CupoCredito { get; private set; }

    private ClienteRef() { }
}

/// <summary>Venta que originó el crédito.</summary>
public sealed class VentaRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Numero { get; private set; } = null!;
    public DateTimeOffset Fecha { get; private set; }

    private VentaRef() { }
}

/// <summary>Usuario de Plataforma (responsable del cobro, quien registra).</summary>
public sealed class UsuarioRef : ITenantOptionalEntity
{
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private UsuarioRef() { }
}

/// <summary>Sucursal de Plataforma.</summary>
public sealed class SucursalRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }

    private SucursalRef() { }
}

/// <summary>Empresa (tabla tenants): su zona horaria decide qué día es "hoy" para la mora.</summary>
public sealed class EmpresaRef
{
    public Guid Id { get; private set; }
    public string NombreComercial { get; private set; } = null!;
    public string? Nit { get; private set; }
    public string ZonaHoraria { get; private set; } = null!;

    private EmpresaRef() { }
}

/// <summary>Tasa de usura de un periodo (global, la carga el Super Admin).</summary>
public sealed class TasaUsuraRef
{
    public Guid Id { get; private set; }
    public string Modalidad { get; private set; } = null!;
    public DateOnly VigenciaDesde { get; private set; }
    public DateOnly VigenciaHasta { get; private set; }
    public decimal TasaEfectivaAnualPct { get; private set; }

    private TasaUsuraRef() { }
}

/// <summary>Festivo cargado por el Super Admin (global): los recordatorios de cobro no salen ese día.</summary>
public sealed class FestivoRef
{
    public DateOnly Fecha { get; private set; }
    public string Pais { get; private set; } = null!;

    private FestivoRef() { }
}
