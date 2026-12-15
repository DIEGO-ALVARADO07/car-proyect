using Inventario.Compras.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Compras.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface IComprasDbContext
{
    DbSet<OrdenCompra> OrdenesCompra { get; }
    DbSet<Recepcion> Recepciones { get; }

    IQueryable<ProductoCompra> Productos { get; }
    IQueryable<ExistenciaCompra> Existencias { get; }
    IQueryable<ProductoProveedorCompra> ProductoProveedores { get; }
    IQueryable<ProveedorCompra> Proveedores { get; }
    IQueryable<CategoriaCompra> Categorias { get; }
    IQueryable<MarcaCompra> Marcas { get; }
    IQueryable<SucursalCompra> Sucursales { get; }
    IQueryable<UsuarioCompra> Usuarios { get; }
    IQueryable<EmpresaCompra> Empresas { get; }

    /// <summary>Bloquea la recepción: dos confirmaciones simultáneas no suman el stock dos veces.</summary>
    Task BloquearRecepcionAsync(Guid recepcionId, CancellationToken ct);

    /// <summary>Bloquea la orden mientras se le suma lo recibido.</summary>
    Task BloquearOrdenAsync(Guid ordenId, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Arma los .xlsx que se exportan (lo implementa Infrastructure con ClosedXML).</summary>
public interface IExcelCompras
{
    /// <param name="cabecera">Pares "dato: valor" que van arriba de la tabla (número de orden, proveedor...).</param>
    /// <param name="filas">Valores por columna: números y fechas quedan como tales para poder sumar en Excel.</param>
    byte[] Tabla(string hoja, IReadOnlyList<(string Dato, string Valor)> cabecera, IReadOnlyList<string> encabezados,
        IReadOnlyList<object?[]> filas);
}

public sealed record ArchivoDto(byte[] Contenido, string Nombre);

/// <summary>RF-COM-01: un producto con stock en o por debajo de su mínimo.</summary>
/// <param name="CantidadSugerida">Máximo − actual; sin máximo, mínimo × 2 − actual.</param>
/// <param name="ProveedorId">El proveedor filtrado o, si no, el principal del producto.</param>
public sealed record FaltanteDto(
    Guid ProductoId,
    string Referencia,
    string? Nombre,
    string? Categoria,
    string? Marca,
    string UnidadMedida,
    decimal StockActual,
    decimal StockMinimo,
    decimal? StockMaximo,
    decimal CantidadSugerida,
    Guid? ProveedorId,
    string? ProveedorNombre,
    string? ProveedorCodigo,
    string? ReferenciaProveedor,
    decimal? CostoProveedor,
    int OtrosProveedores);

/// <summary>RF-COM-02: faltantes agrupados por proveedor ("Sin proveedor" = ProveedorId null).</summary>
public sealed record GrupoFaltantesDto(
    Guid? ProveedorId, string ProveedorNombre, string? ProveedorCodigo, decimal CostoEstimado, List<FaltanteDto> Productos);

public sealed record OrdenLineaDto(
    Guid Id,
    Guid ProductoId,
    string Referencia,
    string? Nombre,
    string? ReferenciaProveedor,
    decimal CantidadPedida,
    decimal CantidadRecibida,
    decimal Pendiente,
    decimal? CostoUnitario);

public sealed record OrdenCompraDto(
    Guid Id,
    string Numero,
    DateOnly Fecha,
    DateOnly? FechaEsperada,
    EstadoOrdenCompra Estado,
    Guid SucursalId,
    Guid ProveedorId,
    string ProveedorNombre,
    string? ProveedorCodigo,
    decimal TotalEstimado,
    string? Notas,
    Guid CreadoPor,
    DateTimeOffset CreadoEn,
    DateTimeOffset? EnviadaEn,
    List<OrdenLineaDto> Lineas);

public sealed record OrdenResumenDto(
    Guid Id, string Numero, DateOnly Fecha, EstadoOrdenCompra Estado, Guid ProveedorId, string ProveedorNombre,
    decimal TotalEstimado, int Productos);

/// <param name="CostoPromedioActual">Costo promedio vigente del producto, para comparar con el de la factura.</param>
public sealed record RecepcionLineaDto(
    Guid Id,
    int Linea,
    Guid? ProductoId,
    string? Referencia,
    string? Nombre,
    string? ReferenciaProveedor,
    string? DescripcionFactura,
    Guid? OrdenCompraDetalleId,
    bool Incluida,
    decimal Cantidad,
    decimal CostoUnitario,
    decimal Subtotal,
    decimal? CostoPromedioActual,
    decimal? PrecioVentaAnterior,
    decimal? PrecioVentaNuevo);

public sealed record RecepcionDto(
    Guid Id,
    EstadoRecepcion Estado,
    OrigenRecepcion Origen,
    DateOnly Fecha,
    Guid SucursalId,
    Guid ProveedorId,
    string ProveedorNombre,
    Guid? OrdenCompraId,
    string? OrdenNumero,
    string? NumeroFacturaProveedor,
    DateOnly? FechaFactura,
    decimal Total,
    int? DiasCredito,
    DateOnly? FechaVencimientoPago,
    Guid RecibidoPor,
    string RecibidoPorNombre,
    DateTimeOffset? ConfirmadoEn,
    string? Notas,
    List<RecepcionLineaDto> Lineas);

public sealed record RecepcionResumenDto(
    Guid Id, EstadoRecepcion Estado, DateOnly Fecha, Guid ProveedorId, string ProveedorNombre, string? NumeroFacturaProveedor,
    decimal Total, DateOnly? FechaVencimientoPago, string? OrdenNumero);

/// <summary>Errores del módulo.</summary>
public static class ComprasErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("compras.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError SinUsuario =
        AppError.Unauthorized("compras.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError ProveedorNoEncontrado =
        AppError.NotFound("proveedor.no_encontrado", "El proveedor no existe.");

    public static readonly AppError ProveedorInactivo =
        AppError.Validation("proveedor.inactivo", "El proveedor está inactivo; reactívelo para hacerle pedidos.");

    public static readonly AppError SucursalNoEncontrada =
        AppError.NotFound("sucursal.no_encontrada", "La sucursal no existe o está inactiva.");

    public static readonly AppError OrdenNoEncontrada =
        AppError.NotFound("orden_compra.no_encontrada", "La orden de compra no existe.");

    public static readonly AppError OrdenOtroProveedor =
        AppError.Validation("recepcion.orden", "La orden de compra es de otro proveedor.");

    public static readonly AppError OrdenCerrada =
        AppError.Conflict("orden_compra.cerrada", "La orden ya está recibida o cancelada: no admite más mercancía.");

    public static readonly AppError RecepcionNoEncontrada =
        AppError.NotFound("recepcion.no_encontrada", "La recepción no existe.");

    public static readonly AppError SinSeleccion =
        AppError.Validation("compras.sin_productos", "Seleccione al menos un producto.");

    public static AppError ProductoNoEncontrado(Guid id) =>
        AppError.NotFound("producto.no_encontrado", $"El producto {id} no existe.");

    public static AppError ProductoInactivo(string referencia) =>
        AppError.Conflict("producto.inactivo", $"El producto '{referencia}' está inactivo.");

    /// <summary>RF-COM-04: sin proveedor no se sabe a quién pedirle.</summary>
    public static AppError SinProveedor(IEnumerable<string> referencias) =>
        AppError.Validation("compras.sin_proveedor",
            $"Estos productos no tienen proveedor: {string.Join(", ", referencias)}. Asígnele uno o elija el proveedor al pedir.");

    /// <summary>RN-29.</summary>
    public static AppError FacturaDuplicada(string numero) =>
        AppError.Conflict("recepcion.factura_duplicada",
            $"La factura {numero} de este proveedor ya se cargó: no se duplica para no sumar dos veces el stock.");

    public static AppError Datos(Exception ex) => AppError.Validation("compras.datos", ex.Message);
}

/// <summary>Textos que la compra deja en el kardex para enlazar el documento.</summary>
public static class DocumentosCompra
{
    public const string Recepcion = "recepcion";
}
