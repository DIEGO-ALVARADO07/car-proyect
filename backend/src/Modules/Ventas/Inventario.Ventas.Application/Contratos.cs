using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface IVentasDbContext
{
    DbSet<Venta> Ventas { get; }
    DbSet<Cliente> Clientes { get; }

    IQueryable<ProductoRef> Productos { get; }
    IQueryable<UsuarioRef> Usuarios { get; }
    IQueryable<SucursalRef> Sucursales { get; }
    IQueryable<EmpresaRef> Empresas { get; }
    IQueryable<ConfiguracionRef> Configuraciones { get; }
    IQueryable<ValorUvtRef> ValoresUvt { get; }

    /// <summary>Bloquea la fila de la venta hasta el final de la transacción.</summary>
    Task BloquearVentaAsync(Guid ventaId, CancellationToken ct);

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
    DateTimeOffset? FechaAutorizacion,
    bool CreditoHabilitado,
    decimal CupoCredito,
    string? Notas,
    DateTimeOffset CreadoEn);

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
    List<VentaPagoDto> Pagos);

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

    public static readonly AppError CreditoNoDisponible =
        AppError.Validation("venta.credito_no_disponible",
            "La venta a crédito llega con el módulo de Cartera; por ahora registre la venta de contado.");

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
