using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Importacion.Application;

public interface IImportacionDbContext
{
    DbSet<ImportacionInventario> Importaciones { get; }
    DbSet<FilaImportacion> Filas { get; }

    /// <summary>Reserva la importación hasta el fin de la transacción: confirmar, cancelar y validar de nuevo van de a uno.</summary>
    Task BloquearImportacionAsync(Guid importacionId, CancellationToken ct);

    /// <summary>Reserva la fila hasta el fin de la transacción: confirmar dos veces a la vez no crea el producto dos veces.</summary>
    Task BloquearFilaAsync(Guid filaId, CancellationToken ct);

    /// <summary>Sucursales de Plataforma, solo para leer (la importación carga el stock en una).</summary>
    IQueryable<SucursalImportacion> Sucursales { get; }

    /// <summary>Empresas y usuarios de Plataforma, solo para leer (la lista de eliminadas del Super Admin).</summary>
    IQueryable<EmpresaImportacion> Empresas { get; }
    IQueryable<UsuarioImportacion> Usuarios { get; }

    /// <summary>RF-IMP-15: los productos que creó la importación y, si ya están en uso, por qué no se pueden retirar.</summary>
    Task<List<ProductoDeImportacion>> ProductosCreadosAsync(Guid importacionId, CancellationToken ct);

    /// <summary>
    /// RF-IMP-15: borra los productos que creó la importación y que nadie ha usado, con su carga inicial, y
    /// devuelve cuántos fueron. La API no tiene permiso para borrar el kardex: lo hace una función de la base.
    /// </summary>
    Task<int> RetirarProductosAsync(Guid importacionId, CancellationToken ct);

    /// <summary>
    /// RF-IMP-14: borra los productos que creó la importación y guarda una copia para poder reactivarla. Los que ya
    /// están en uso solo se tocan con <paramref name="incluirUsados"/>: quedan inactivos y sin stock, con su historia.
    /// </summary>
    Task<ProductosEliminados> EliminarProductosAsync(Guid importacionId, bool incluirUsados, Guid usuarioId, CancellationToken ct);

    /// <summary>RF-PLT-18: devuelve los productos que se llevó <see cref="EliminarProductosAsync"/>, con su stock y su historia.</summary>
    Task<ProductosRestaurados> RestaurarProductosAsync(Guid importacionId, Guid usuarioId, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Vista de SOLO LECTURA de una sucursal.</summary>
public sealed class SucursalImportacion : SharedKernel.Domain.ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public bool EsPrincipal { get; private set; }
    public bool Activa { get; private set; }

    private SucursalImportacion() { }
}

/// <summary>Vista de SOLO LECTURA de una empresa.</summary>
public sealed class EmpresaImportacion
{
    public Guid Id { get; private set; }
    public string NombreComercial { get; private set; } = null!;

    private EmpresaImportacion() { }
}

/// <summary>Vista de SOLO LECTURA de un usuario.</summary>
public sealed class UsuarioImportacion : SharedKernel.Domain.ITenantOptionalEntity
{
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private UsuarioImportacion() { }
}

/// <summary>Un producto que creó una importación (fila de app_productos_de_importacion).</summary>
public sealed class ProductoDeImportacion
{
    public Guid ProductoId { get; set; }
    public string Referencia { get; set; } = null!;
    public string? Nombre { get; set; }

    /// <summary>ventas, solicitudes, compras, conteos, movimientos u otra_importacion; null = nadie lo ha usado.</summary>
    public string? Motivo { get; set; }

    /// <summary>true si alguien lo cambió a mano después de importarlo.</summary>
    public bool Editado { get; set; }
}

/// <summary>Qué pasó con los productos al eliminar su importación.</summary>
public sealed class ProductosEliminados
{
    public int Borrados { get; set; }

    /// <summary>Estaban en uso: quedaron inactivos y sin stock.</summary>
    public int Inactivados { get; set; }

    /// <summary>Estaban en uso y no se pidió borrarlos: siguen en el inventario.</summary>
    public int Conservados { get; set; }
}

public sealed class ProductosRestaurados
{
    public int Restaurados { get; set; }

    /// <summary>No volvieron porque la empresa ya tiene otro producto con esa referencia.</summary>
    public int SinRestaurar { get; set; }
}

/// <summary>Hoja de Excel leída: encabezados y filas con datos (las vacías ya se quitaron).</summary>
/// <param name="Filas">Número de fila en Excel y sus celdas, en el orden de los encabezados.</param>
public sealed record HojaLeida(IReadOnlyList<string> Encabezados, IReadOnlyList<(int Numero, IReadOnlyList<Celda> Celdas)> Filas);

/// <summary>Lee y escribe archivos .xlsx (lo implementa Infrastructure con ClosedXML).</summary>
public interface IArchivosExcel
{
    /// <summary>Lee la primera hoja con datos. Falla con mensaje claro si no es un .xlsx válido o supera el máximo de filas.</summary>
    Result<HojaLeida> Leer(Stream archivo, int maxFilas);

    /// <summary>RF-IMP-01: plantilla con hoja de datos, hoja de instrucciones y hoja de ejemplos.</summary>
    byte[] Plantilla(IReadOnlyList<Columna> columnas, IReadOnlyList<IReadOnlyDictionary<string, string>> ejemplos, IReadOnlyList<string> instrucciones);

    /// <summary>RF-IMP-09: reporte de filas con problemas.</summary>
    byte[] Reporte(IReadOnlyList<string> encabezados, IReadOnlyList<IReadOnlyList<string>> filas);
}

public static class ImportacionErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("importacion.sin_empresa", "La importación la hace un usuario de una empresa.");

    public static readonly AppError SinUsuario =
        AppError.Unauthorized("importacion.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError NoEncontrada =
        AppError.NotFound("importacion.no_encontrada", "La importación no existe.");

    public static readonly AppError NoEliminada =
        AppError.NotFound("importacion.no_eliminada", "Esa importación no está eliminada o ya se borró del todo.");

    public static readonly AppError SucursalNoEncontrada =
        AppError.NotFound("sucursal.no_encontrada", "La sucursal no existe o está inactiva.");

    public static readonly AppError SinFilas =
        AppError.Validation("importacion.vacia", "El archivo no tiene filas con datos debajo de los encabezados.");

    public static readonly AppError SinColumnas =
        AppError.Validation("importacion.columnas",
            "No se reconoció ninguna columna. Use la plantilla o encabezados como Referencia, Nombre, Precio venta, Cantidad.");

    public static AppError Archivo(string mensaje) => AppError.Validation("importacion.archivo", mensaje);

    public static AppError Estado(string mensaje) => AppError.Conflict("importacion.estado", mensaje);
}
