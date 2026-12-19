using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Parametros;

/// <summary>
/// Valor de la UVT (Unidad de Valor Tributario) de un año, que fija la DIAN. Lo carga el Super
/// Admin y vale para todas las empresas. Con él se marca la venta que requiere factura
/// electrónica (RF-VEN-17: total ≥ 5 UVT).
/// </summary>
public sealed class ValorUvt : IAuditable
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
/// RF-CAR-22 / RN-19: tasa de usura (tasa efectiva anual máxima) que certifica la
/// Superintendencia Financiera para un periodo, normalmente un mes. La carga el Super Admin y vale
/// para todas las empresas: ninguna puede cobrar intereses por encima.
/// </summary>
public sealed class TasaUsura : IAuditable
{
    public const string ConsumoOrdinario = "consumo_ordinario";
    public const int MaxFuente = 200;

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string Modalidad { get; private set; } = ConsumoOrdinario;
    public DateOnly VigenciaDesde { get; private set; }
    public DateOnly VigenciaHasta { get; private set; }
    public decimal TasaEfectivaAnualPct { get; private set; }

    /// <summary>Resolución o enlace de donde se tomó la tasa.</summary>
    public string? Fuente { get; private set; }
    public DateTimeOffset ActualizadoEn { get; private set; }

    private TasaUsura() { }

    public static TasaUsura Crear(DateOnly desde, DateOnly hasta, decimal tasaEfectivaAnualPct, string? fuente, DateTimeOffset ahora)
    {
        var tasa = new TasaUsura { VigenciaDesde = desde };
        tasa.Actualizar(hasta, tasaEfectivaAnualPct, fuente, ahora);
        return tasa;
    }

    public void Actualizar(DateOnly hasta, decimal tasaEfectivaAnualPct, string? fuente, DateTimeOffset ahora)
    {
        if (VigenciaDesde.Year is < 2000 or > 2100) throw new DomainException("La fecha de inicio de la vigencia no es válida.");
        if (hasta < VigenciaDesde) throw new DomainException("La vigencia termina antes de empezar.");
        if (hasta.DayNumber - VigenciaDesde.DayNumber > 366) throw new DomainException("La vigencia de la tasa de usura no puede pasar de un año.");
        if (tasaEfectivaAnualPct is <= 0 or >= 1000) throw new DomainException("La tasa de usura debe estar entre 0 y 1000 % efectivo anual.");
        if (decimal.Round(tasaEfectivaAnualPct, 3) != tasaEfectivaAnualPct)
            throw new DomainException("La tasa de usura admite máximo 3 decimales.");

        VigenciaHasta = hasta;
        TasaEfectivaAnualPct = tasaEfectivaAnualPct;
        Fuente = Texto.Opcional(fuente, MaxFuente, "La fuente");
        ActualizadoEn = ahora;
    }
}

/// <summary>
/// Reglas del negocio que decide el Dueño. Va en su propia tabla (y no en tenants) porque la fila
/// de la empresa solo la modifica el Super Admin. Si la empresa no tiene fila, valen los valores
/// por defecto.
/// </summary>
public sealed class ConfiguracionEmpresa : ITenantEntity, IAuditable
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

/// <summary>
/// RF-PLT-16: día festivo de un país. Lo carga el Super Admin cada año (o se cargan los calculados
/// por la Ley Emiliani); vale para todas las empresas. Los recordatorios de cobro no salen en
/// festivo (RN-11, Ley 2300).
/// </summary>
public sealed class Festivo
{
    public const int MaxNombre = 100;

    public DateOnly Fecha { get; private set; }
    public string Pais { get; private set; } = FestivosColombia.Pais;
    public string Nombre { get; private set; } = null!;

    private Festivo() { }

    public static Festivo Crear(DateOnly fecha, string? nombre) => new()
    {
        Fecha = fecha,
        Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre del festivo"),
    };
}
