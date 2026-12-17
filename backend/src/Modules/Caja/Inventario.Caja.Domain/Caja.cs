using Inventario.SharedKernel.Domain;

namespace Inventario.Caja.Domain;

public enum EstadoSesionCaja
{
    Abierta,
    Cerrada,
}

/// <summary>Por qué entró o salió dinero de la caja. Cada tipo tiene un sentido fijo.</summary>
public enum TipoMovimientoCaja
{
    /// <summary>Pago de una venta de contado (o la cuota inicial de un crédito). Entrada.</summary>
    Venta,
    /// <summary>Abono a un crédito. Entrada.</summary>
    Abono,
    /// <summary>Gasto pagado con dinero de la caja. Salida.</summary>
    Gasto,
    /// <summary>Otro ingreso (ej. base adicional). Entrada.</summary>
    IngresoOtro,
    /// <summary>Dinero que se saca de la caja (ej. para consignar). Salida.</summary>
    Retiro,
    /// <summary>Devolución del dinero de una venta anulada. Salida.</summary>
    Anulacion,
    /// <summary>Reembolso de una devolución de productos (RF-VEN-13). Salida.</summary>
    Devolucion,
}

/// <summary>
/// Caja de un vendedor en una sucursal (decisión del cliente: una caja por vendedor). Se crea
/// sola la primera vez que el vendedor abre caja en esa sucursal.
/// </summary>
public sealed class CajaRegistradora : Entity, ITenantEntity
{
    public const int MaxNombre = 60;

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public bool Activa { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private CajaRegistradora() { }

    public static CajaRegistradora ParaUsuario(Guid tenantId, Guid sucursalId, Guid usuarioId, string nombreUsuario, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty || sucursalId == Guid.Empty || usuarioId == Guid.Empty)
            throw new DomainException("La caja necesita empresa, sucursal y responsable.");

        var nombre = $"Caja de {nombreUsuario.Trim()}";
        return new CajaRegistradora
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            UsuarioId = usuarioId,
            Nombre = nombre.Length > MaxNombre ? nombre[..MaxNombre] : nombre,
            Activa = true,
            CreadoEn = ahora,
        };
    }
}

/// <summary>
/// RF-CAJ-01/03: turno de caja de un vendedor. Se abre con un monto inicial, recibe movimientos
/// y se cierra con el arqueo: efectivo esperado contra efectivo contado.
/// </summary>
public sealed class SesionCaja : Entity, ITenantEntity, IAuditable
{
    /// <summary>RF-AUD-01: se auditan los cambios (cierre, anulación...), no cada creación.</summary>
    bool IAuditable.DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) =>
        cambio == CambioAuditado.Modificado;


    public const int MaxJustificacion = 300;

    public Guid TenantId { get; private set; }
    public Guid CajaId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public EstadoSesionCaja Estado { get; private set; }
    public DateTimeOffset AbiertaEn { get; private set; }
    public decimal MontoApertura { get; private set; }
    public DateTimeOffset? CerradaEn { get; private set; }
    public Guid? CerradaPor { get; private set; }
    public decimal? EfectivoEsperado { get; private set; }
    public decimal? EfectivoContado { get; private set; }
    public decimal? Diferencia { get; private set; }
    public string? Justificacion { get; private set; }

    public bool EstaAbierta => Estado == EstadoSesionCaja.Abierta;

    private SesionCaja() { }

    public static SesionCaja Abrir(CajaRegistradora caja, Guid usuarioId, decimal montoApertura, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(caja);
        if (!caja.Activa) throw new DomainException("La caja está inactiva.");
        if (usuarioId == Guid.Empty) throw new DomainException("La sesión de caja necesita un usuario.");
        Dinero.Validar(montoApertura, "El monto de apertura", permitirCero: true);

        return new SesionCaja
        {
            TenantId = caja.TenantId,
            CajaId = caja.Id,
            SucursalId = caja.SucursalId,
            UsuarioId = usuarioId,
            Estado = EstadoSesionCaja.Abierta,
            AbiertaEn = ahora,
            MontoApertura = montoApertura,
        };
    }

    /// <summary>
    /// Arqueo. RN-13: si lo contado no cuadra con lo esperado, la diferencia necesita justificación.
    /// </summary>
    /// <param name="efectivoEsperado">Monto de apertura + movimientos en efectivo (lo calcula el caso de uso).</param>
    public void Cerrar(decimal efectivoEsperado, decimal efectivoContado, string? justificacion, Guid usuarioId, DateTimeOffset ahora)
    {
        if (!EstaAbierta) throw new DomainException("La sesión de caja ya está cerrada.");
        Dinero.Validar(efectivoContado, "El efectivo contado", permitirCero: true);

        var diferencia = efectivoContado - efectivoEsperado;
        var texto = Texto.Opcional(justificacion, MaxJustificacion, "La justificación");
        if (diferencia != 0 && texto is null)
            throw new DomainException(
                $"El efectivo contado no cuadra (diferencia de {diferencia:N2}): escriba la justificación.");

        Estado = EstadoSesionCaja.Cerrada;
        CerradaEn = ahora;
        CerradaPor = usuarioId;
        EfectivoEsperado = efectivoEsperado;
        EfectivoContado = efectivoContado;
        Diferencia = diferencia;
        Justificacion = texto;
    }
}

/// <summary>
/// RF-CAJ-02: una línea del libro de caja. El valor lleva signo (+ entra, − sale). La aplicación
/// solo REGISTRA el dinero: no procesa pagos. Es inmutable; un error se corrige con otro movimiento.
/// </summary>
public sealed class MovimientoCaja : Entity, ITenantEntity
{
    public const int MaxDescripcion = 200;
    public const int MaxDocumentoTipo = 30;

    public Guid TenantId { get; private set; }
    public Guid SesionCajaId { get; private set; }
    public TipoMovimientoCaja Tipo { get; private set; }
    public MetodoPago MetodoPago { get; private set; }
    public decimal Valor { get; private set; }
    public string? DocumentoTipo { get; private set; }
    public Guid? DocumentoId { get; private set; }
    public string? Descripcion { get; private set; }
    public Guid UsuarioId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }

    private MovimientoCaja() { }

    /// <param name="valor">Con signo: debe coincidir con el sentido del tipo.</param>
    public static MovimientoCaja Registrar(
        SesionCaja sesion, TipoMovimientoCaja tipo, MetodoPago metodo, decimal valor,
        string? documentoTipo, Guid? documentoId, string? descripcion, Guid usuarioId, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!sesion.EstaAbierta) throw new DomainException("La sesión de caja está cerrada.");
        if (usuarioId == Guid.Empty) throw new DomainException("El movimiento de caja necesita el usuario que lo hace.");
        if (!Enum.IsDefined(metodo)) throw new DomainException("El método de pago no es válido.");
        if (valor == 0) throw new DomainException("El valor del movimiento no puede ser cero.");
        Dinero.Validar(Math.Abs(valor), "El valor", permitirCero: false);

        var sentido = Sentido(tipo);
        if (sentido > 0 && valor < 0) throw new DomainException($"Un movimiento de tipo {tipo} solo puede sumar dinero.");
        if (sentido < 0 && valor > 0) throw new DomainException($"Un movimiento de tipo {tipo} solo puede restar dinero.");

        var texto = Texto.Opcional(descripcion, MaxDescripcion, "La descripción");
        if ((tipo is TipoMovimientoCaja.Retiro or TipoMovimientoCaja.IngresoOtro) && texto is null)
            throw new DomainException("Escriba el motivo del retiro o del ingreso.");

        return new MovimientoCaja
        {
            TenantId = sesion.TenantId,
            SesionCajaId = sesion.Id,
            Tipo = tipo,
            MetodoPago = metodo,
            Valor = valor,
            DocumentoTipo = Texto.Opcional(documentoTipo, MaxDocumentoTipo, "El tipo de documento"),
            DocumentoId = documentoId,
            Descripcion = texto,
            UsuarioId = usuarioId,
            Fecha = ahora,
        };
    }

    /// <summary>+1 entrada, −1 salida.</summary>
    public static int Sentido(TipoMovimientoCaja tipo) => tipo switch
    {
        TipoMovimientoCaja.Venta or TipoMovimientoCaja.Abono or TipoMovimientoCaja.IngresoOtro => 1,
        TipoMovimientoCaja.Gasto or TipoMovimientoCaja.Retiro or TipoMovimientoCaja.Anulacion or TipoMovimientoCaja.Devolucion => -1,
        _ => throw new DomainException("Tipo de movimiento de caja no válido."),
    };
}

/// <summary>Valores en pesos: no negativos y con máximo 2 decimales.</summary>
public static class Dinero
{
    public static void Validar(decimal valor, string campo, bool permitirCero)
    {
        if (valor < 0 || (!permitirCero && valor == 0))
            throw new DomainException($"{campo} debe ser mayor {(permitirCero ? "o igual a" : "que")} cero.");
        if (decimal.Round(valor, 2) != valor) throw new DomainException($"{campo} admite máximo 2 decimales.");
    }
}

/// <summary>Vista de SOLO LECTURA de un usuario (tabla de Plataforma).</summary>
public sealed class UsuarioRef : ITenantOptionalEntity
{
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private UsuarioRef() { }
}

/// <summary>Vista de SOLO LECTURA de una sucursal (tabla de Plataforma).</summary>
public sealed class SucursalRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public bool EsPrincipal { get; private set; }
    public bool Activa { get; private set; }

    private SucursalRef() { }
}

/// <summary>Sucursal asignada a un usuario (tabla de Plataforma). Sin filas = puede trabajar en todas.</summary>
public sealed class UsuarioSucursalRef
{
    public Guid UsuarioId { get; private set; }
    public Guid SucursalId { get; private set; }

    private UsuarioSucursalRef() { }
}
