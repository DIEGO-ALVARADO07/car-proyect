using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Parametros;

/// <summary>
/// Valor de la UVT (Unidad de Valor Tributario) de un año, que fija la DIAN. Lo carga el Super
/// Admin y vale para todas las empresas. Con él se marca la venta que requiere factura
/// electrónica (RF-VEN-17: total ≥ 5 UVT).
/// </summary>
public sealed class ValorUvt
{
    public int Anio { get; private set; }
    public decimal Valor { get; private set; }
    public DateTimeOffset ActualizadoEn { get; private set; }

    private ValorUvt() { }

    public static ValorUvt Crear(int anio, decimal valor, DateTimeOffset ahora)
    {
        var uvt = new ValorUvt { Anio = ValidarAnio(anio) };
        uvt.Actualizar(valor, ahora);
        return uvt;
    }

    public void Actualizar(decimal valor, DateTimeOffset ahora)
    {
        if (valor <= 0) throw new DomainException("El valor de la UVT debe ser mayor que cero.");
        if (decimal.Round(valor, 2) != valor) throw new DomainException("El valor de la UVT admite máximo 2 decimales.");
        Valor = valor;
        ActualizadoEn = ahora;
    }

    private static int ValidarAnio(int anio) =>
        anio is >= 2000 and <= 2100 ? anio : throw new DomainException("El año de la UVT no es válido.");
}

/// <summary>
/// Reglas del negocio que decide el Dueño. Va en su propia tabla (y no en tenants) porque la fila
/// de la empresa solo la modifica el Super Admin. Si la empresa no tiene fila, valen los valores
/// por defecto.
/// </summary>
public sealed class ConfiguracionEmpresa : ITenantEntity
{
    public Guid TenantId { get; private set; }

    /// <summary>RF-INV-09: false = no se vende más de lo que hay en stock.</summary>
    public bool PermitirStockNegativo { get; private set; }

    public Guid? ActualizadoPor { get; private set; }
    public DateTimeOffset ActualizadoEn { get; private set; }

    private ConfiguracionEmpresa() { }

    public static ConfiguracionEmpresa PorDefecto(Guid tenantId)
    {
        if (tenantId == Guid.Empty) throw new DomainException("La configuración debe pertenecer a una empresa.");
        return new ConfiguracionEmpresa { TenantId = tenantId };
    }

    public void Cambiar(bool permitirStockNegativo, Guid usuarioId, DateTimeOffset ahora)
    {
        PermitirStockNegativo = permitirStockNegativo;
        ActualizadoPor = usuarioId;
        ActualizadoEn = ahora;
    }
}

/// <summary>
/// RN-17: siguiente número de un tipo de documento por empresa y sucursal. Solo lo cambia
/// <c>IConsecutivos</c> con una instrucción atómica; esta clase existe para crear la tabla.
/// </summary>
public sealed class Consecutivo : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? SucursalId { get; private set; }
    public string TipoDocumento { get; private set; } = null!;
    public string Prefijo { get; private set; } = "";
    public long SiguienteNumero { get; private set; }

    private Consecutivo() { }
}
