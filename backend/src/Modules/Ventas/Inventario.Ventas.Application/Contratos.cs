using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface IVentasDbContext
{
    DbSet<Venta> Ventas { get; }
    DbSet<Devolucion> Devoluciones { get; }
    DbSet<Cliente> Clientes { get; }
    IQueryable<AutorizacionCliente> AutorizacionesClientes { get; }
    DbSet<SolicitudCredito> SolicitudesCredito { get; }

    IQueryable<ProductoRef> Productos { get; }
    IQueryable<UsuarioRef> Usuarios { get; }
    IQueryable<SucursalRef> Sucursales { get; }
    IQueryable<EmpresaRef> Empresas { get; }
    IQueryable<ConfiguracionRef> Configuraciones { get; }
    IQueryable<ValorUvtRef> ValoresUvt { get; }
    IQueryable<CreditoRef> Creditos { get; }

    /// <summary>Bloquea la fila de la venta hasta el final de la transacción.</summary>
    Task BloquearVentaAsync(Guid ventaId, CancellationToken ct);

    /// <summary>Bloquea la fila de la solicitud: dos aprobaciones simultáneas no crean dos ventas.</summary>
    Task BloquearSolicitudAsync(Guid solicitudId, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record ClienteDto(
    Guid Id,
    TipoDocumento TipoDocumento,
    string NumeroDocumento,
    string Nombre,
    string? Telefono,
    string? Whatsapp,
    string? Email,
    string? Direccion,
    string? Ciudad,
    bool AutorizaDatos,
    bool AutorizaWhatsapp,
    bool AutorizaLlamada,
    bool AutorizaEmail,
    DateTimeOffset? FechaAutorizacion,
    bool CreditoHabilitado,
    DateTimeOffset? CreditoHabilitadoEn,
    decimal CupoCredito,
    string? Notas,
    DateTimeOffset CreadoEn);

/// <summary>Una autorización, un cambio de canales o un retiro (null en un canal = no autorizado).</summary>
public sealed record AutorizacionClienteDto(
    Guid Id, DateTimeOffset Fecha, OrigenAutorizacion Origen, string? UsuarioNombre, bool Datos, string? Whatsapp, string? Llamada,
    string? Correo, string Texto);

public sealed record TextoAutorizacionDto(string Texto);

public sealed record ClienteResumenDto(Guid Id, TipoDocumento TipoDocumento, string NumeroDocumento, string Nombre, string? Telefono);

/// <summary>Línea de la venta. El costo solo se muestra con permiso de ver costos.</summary>
public sealed record VentaLineaDto(
    Guid Id,
    Guid ProductoId,
    string Referencia,
    string Descripcion,
    decimal Cantidad,
    decimal PrecioUnitario,
    decimal Descuento,
    decimal Subtotal,
    decimal? CostoUnitario);

public sealed record VentaPagoDto(MetodoPago MetodoPago, decimal Valor, string? Referencia);

/// <summary>RF-VEN-10: todo lo necesario para facturar a mano en el sistema del negocio.</summary>
public sealed record VentaDto(
    Guid Id,
    string Numero,
    DateTimeOffset Fecha,
    TipoVenta Tipo,
    EstadoVenta Estado,
    Guid SucursalId,
    string SucursalNombre,
    Guid VendedorId,
    string VendedorNombre,
    Guid SesionCajaId,
    ClienteResumenDto? Cliente,
    decimal Subtotal,
    decimal DescuentoTotal,
    decimal Total,
    decimal? CostoTotal,
    decimal? Margen,
    bool RequiereFacturaElectronica,
    EstadoFacturacion EstadoFacturacion,
    string? NumeroFacturaExterna,
    DateTimeOffset? FacturadaEn,
    string? MotivoAnulacion,
    DateTimeOffset? AnuladaEn,
    string? Notas,
    List<VentaLineaDto> Lineas,
    List<VentaPagoDto> Pagos,
    Guid? CreditoId,
    List<DevolucionDto> Devoluciones);

/// <summary>RF-CAR-15: el primer crédito de un cliente esperando la decisión del Dueño.</summary>
public sealed record SolicitudCreditoDto(
    Guid Id,
    Guid SucursalId,
    ClienteResumenDto Cliente,
    Guid SolicitadoPor,
    string SolicitadoPorNombre,
    decimal Total,
    decimal CuotaInicial,
    int NumeroCuotas,
    FrecuenciaCuotas Frecuencia,
    DateOnly FechaPrimerVencimiento,
    EstadoSolicitudCredito Estado,
    DateTimeOffset CreadoEn,
    DateTimeOffset ExpiraEn,
    Guid? ResueltoPor,
    DateTimeOffset? ResueltoEn,
    string? MotivoRechazo,
    Guid? VentaId,
    List<LineaCarrito> Lineas,
    decimal DescuentoGeneral,
    List<PagoCarrito> Pagos,
    string? Notas);

/// <summary>
/// Lo que deja registrar una venta: la venta, o (crédito de un cliente sin crédito habilitado) la
/// solicitud que espera la aprobación del Dueño.
/// </summary>
public sealed record RegistroVentaDto(VentaDto? Venta, SolicitudCreditoDto? Solicitud);

public sealed record VentaResumenDto(
    Guid Id,
    string Numero,
    DateTimeOffset Fecha,
    TipoVenta Tipo,
    EstadoVenta Estado,
    Guid VendedorId,
    string VendedorNombre,
    Guid? ClienteId,
    string? ClienteNombre,
    decimal Total,
    bool RequiereFacturaElectronica,
    EstadoFacturacion EstadoFacturacion,
    string? NumeroFacturaExterna);

/// <summary>Errores del módulo.</summary>
public static class VentasErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("ventas.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError SinUsuario =
        AppError.Unauthorized("ventas.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError VentaNoEncontrada =
        AppError.NotFound("venta.no_encontrada", "La venta no existe.");

    public static readonly AppError YaAnulada =
        AppError.Conflict("venta.anulada", "La venta ya está anulada.");

    public static readonly AppError CreditoSinCliente =
        AppError.Validation("venta.credito_sin_cliente", "La venta a crédito necesita un cliente identificado (RN-07).");

    public static readonly AppError CreditoSinPlan =
        AppError.Validation("venta.credito_sin_plan", "La venta a crédito necesita el número de cuotas, la frecuencia y el primer vencimiento.");

    /// <summary>Ley 1581 de 2012.</summary>
    public static readonly AppError CreditoSinAutorizacion =
        AppError.Validation("credito.sin_autorizacion_datos",
            "Para darle crédito, el cliente debe autorizar el tratamiento de sus datos personales.");

    /// <summary>RF-CAR-18.</summary>
    public static readonly AppError ClienteEnMora =
        AppError.Conflict("credito.cliente_en_mora",
            "El cliente tiene cuotas vencidas: solo el Dueño puede autorizarle un crédito nuevo.");

    public static readonly AppError SolicitudPendiente =
        AppError.Conflict("solicitud.pendiente", "El cliente ya tiene una solicitud de crédito esperando la decisión del Dueño.");

    public static readonly AppError SolicitudNoEncontrada =
        AppError.NotFound("solicitud.no_encontrada", "La solicitud de crédito no existe.");

    public static readonly AppError SolicitudVencida =
        AppError.Conflict("solicitud.vencida", "La solicitud venció sin respuesta: el vendedor debe crear una nueva.");

    public static readonly AppError SolicitudResuelta =
        AppError.Conflict("solicitud.resuelta", "La solicitud ya fue aprobada, rechazada o cancelada.");

    public static readonly AppError SinPermisoSolicitud =
        AppError.Forbidden("solicitud.sin_permiso", "Solo quien hizo la solicitud o el Dueño pueden cancelarla.");

    public static readonly AppError SinPermisoHabilitar =
        AppError.Forbidden("cliente.sin_permiso_credito", "Solo el Dueño habilita o deshabilita el crédito de un cliente.");

    public static readonly AppError SinCajaParaAprobar =
        AppError.Conflict("caja.sin_sesion",
            "Ni el vendedor que pidió el crédito ni usted tienen caja abierta: abra una para registrar la venta.");

    /// <summary>RF-CAR-04 / 17.</summary>
    public static AppError CupoExcedido(decimal disponible) =>
        AppError.Conflict("credito.cupo_excedido",
            $"El crédito supera el cupo disponible del cliente ({disponible:N2}); solo el Dueño puede autorizarlo.");

    public static readonly AppError SinLineas =
        AppError.Validation("venta.sin_lineas", "La venta necesita al menos un producto.");

    public static readonly AppError ClienteNoEncontrado =
        AppError.NotFound("cliente.no_encontrado", "El cliente no existe.");

    public static readonly AppError ClienteDuplicado =
        AppError.Conflict("cliente.documento_en_uso", "Ya existe un cliente con ese tipo y número de documento.");

    public static readonly AppError ClienteAmbiguo =
        AppError.Validation("venta.cliente", "Envíe el id de un cliente existente o los datos de uno nuevo, pero no ambos.");

    public static readonly AppError SinCajaParaDevolver =
        AppError.Conflict("caja.sin_sesion",
            "La caja donde se cobró la venta ya está cerrada: abre tu caja para registrar la devolución del dinero.");

    public static AppError ProductoNoEncontrado(Guid id) =>
        AppError.NotFound("producto.no_encontrado", $"El producto {id} no existe.");

    public static AppError ProductoInactivo(string referencia) =>
        AppError.Conflict("producto.inactivo", $"El producto '{referencia}' está inactivo y no se puede vender.");

    /// <summary>RN-03: un producto pendiente sin precio no se vende.</summary>
    public static AppError SinPrecio(string referencia) =>
        AppError.Conflict("producto.sin_precio",
            $"El producto '{referencia}' no tiene precio de venta: complételo en la bandeja de pendientes antes de venderlo.");

    public static AppError DescuentoExcedido(decimal tope) =>
        AppError.Forbidden("venta.descuento_excedido", $"El descuento supera tu máximo permitido ({tope:0.##} %).");

    public static AppError Datos(Exception ex) => AppError.Validation("venta.datos", ex.Message);
}
