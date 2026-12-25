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
