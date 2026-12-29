using Inventario.Catalogo.Application;
using Inventario.Existencias.Application;
using Inventario.Existencias.Domain;
using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Inventario.Importacion.Application;

/// <param name="FilasProcesadas">Avance mientras se guarda: filas ya resueltas (guardadas, omitidas, fallidas o con error) de TotalFilas.</param>
public sealed record ImportacionDto(
    Guid Id,
    string NombreArchivo,
    EstadoImportacion Estado,
    Guid SucursalId,
    int TotalFilas,
    int FilasOk,
    int FilasPendientes,
    int FilasDuplicadas,
    int FilasError,
    int ProductosCreados,
    int ProductosActualizados,
    int FilasOmitidas,
    int FilasFallidas,
    int FilasProcesadas,
    string[] ColumnasReconocidas,
    string[] ProveedoresNoEncontrados,
    DateTimeOffset CreadoEn,
    DateTimeOffset? ProcesadaEn);

public sealed record FilaDto(
    Guid Id,
    int NumeroFila,
    ResultadoFila Resultado,
    AccionDuplicado? AccionDuplicado,
    Guid? ProductoExistenteId,
    DatosFila Datos,
    List<string> Observaciones,
    bool Procesada,
    Guid? ProductoId,
    string? EstadoProducto,
    string? ErrorProceso);

public sealed record SubirImportacionCommand(Stream Archivo, string NombreArchivo, long Tamano, Guid? SucursalId);

/// <param name="NumerosFila">Null = todas las filas duplicadas.</param>
public sealed record AccionDuplicadosCommand(AccionDuplicado Accion, IReadOnlyList<int>? NumerosFila);

public sealed record ArchivoGenerado(string Nombre, byte[] Contenido);

internal static class ImportacionConsultas
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public const int MaxFilas = 20_000;

    public static async Task<ImportacionDto?> ObtenerAsync(IImportacionDbContext db, Guid id, CancellationToken ct) =>
        await db.Importaciones.AsNoTracking().Where(i => i.Id == id).Select(ADto).FirstOrDefaultAsync(ct);

    public static readonly System.Linq.Expressions.Expression<Func<ImportacionInventario, ImportacionDto>> ADto = i =>
        new ImportacionDto(i.Id, i.NombreArchivo, i.Estado, i.SucursalId, i.TotalFilas, i.FilasOk, i.FilasPendientes,
            i.FilasDuplicadas, i.FilasError, i.ProductosCreados, i.ProductosActualizados, i.FilasOmitidas, i.FilasFallidas,
            i.Estado == EstadoImportacion.Procesada ? i.TotalFilas
                : i.Estado == EstadoImportacion.Procesando
                    ? i.Filas.Count(f => f.Procesada || f.ErrorProceso != null || f.Resultado == ResultadoFila.Error)
                    : 0,
            i.ColumnasReconocidas, i.ProveedoresNoEncontrados, i.CreadoEn, i.ProcesadaEn);

    public static Task<ImportacionInventario?> CargarAsync(IImportacionDbContext db, Guid id, CancellationToken ct) =>
        db.Importaciones.Include(i => i.Filas).FirstOrDefaultAsync(i => i.Id == id, ct);

    public static FilaDto FilaADto(FilaImportacion f) => new(f.Id, f.NumeroFila, f.Resultado, f.AccionDuplicado,
        f.ProductoExistenteId, f.Datos, f.Observaciones, f.Procesada, f.ProductoId, f.EstadoProducto, f.ErrorProceso);
}

/// <summary>RF-IMP-01: plantilla .xlsx con las columnas de la plantilla de industria de la empresa.</summary>
public sealed class DescargarPlantillaHandler(ImportacionCatalogo catalogo, IArchivosExcel excel)
{
    public async Task<ArchivoGenerado> HandleAsync(CancellationToken ct)
    {
        var plantilla = await catalogo.PlantillaAsync(ct);
        var columnas = Columnas.ParaEsquema(plantilla?.Atributos ?? []);

        var ejemplos = new List<IReadOnlyDictionary<string, string>>
        {
            new Dictionary<string, string>
            {
                [Columnas.Referencia] = "0986AB1234", [Columnas.Nombre] = "Pastillas de freno delanteras",
                [Columnas.Categoria] = "Frenos", [Columnas.Subcategoria] = "Pastillas", [Columnas.Marca] = "Bosch",
                [Columnas.Unidad] = "JGO", [Columnas.Costo] = "75000", [Columnas.PrecioVenta] = "120000",
                [Columnas.Cantidad] = "8", [Columnas.StockMinimo] = "2", [Columnas.Ubicacion] = "Estante A3",
                [Columnas.Proveedor] = "045", [Columnas.ReferenciaProveedor] = "BO-0986AB1234",
            },
            new Dictionary<string, string>
            {
                [Columnas.Referencia] = "BKR6E-11", [Columnas.Nombre] = "Bujía de encendido",
                [Columnas.Categoria] = "Encendido", [Columnas.Marca] = "NGK", [Columnas.Costo] = "9.500",
                [Columnas.PrecioVenta] = "$ 16.000", [Columnas.Cantidad] = "40",
            },
        };
        if (plantilla?.Codigo == "REPUESTOS_AUTO")
        {
            ((Dictionary<string, string>)ejemplos[0])[Columnas.PrefijoAtributo + "lado"] = "Delantero";
            ((Dictionary<string, string>)ejemplos[0])[Columnas.PrefijoAtributo + "origen"] = "Homologado";
        }

        string[] instrucciones =
        [
            "Llene la hoja 'Productos' desde la fila 2. No cambie los encabezados (puede borrar columnas que no use).",
            "También puede subir su propio Excel: se reconocen encabezados parecidos (Código, Precio, Stock, Existencia...).",
            "Solo es obligatorio identificar el producto: referencia o nombre. Si falta la referencia se genera una provisional.",
            "Las filas incompletas NO se pierden: el producto queda 'pendiente' y aparece en la bandeja de pendientes.",
            "Los valores en pesos pueden ir como 120000, 120.000 o $ 120.000.",
            "Categorías y marcas que no existan se crean solas. El proveedor debe existir (por nombre o por código/alias).",
            "Si una referencia ya existe, en la vista previa elige: omitir (por defecto), actualizar o crear como nuevo.",
            "Al actualizar, las celdas vacías no borran datos y el stock queda igual a la cantidad del archivo.",
            $"Máximo {ImportacionConsultas.MaxFilas:N0} filas y 10 MB por archivo. Los ejemplos están en la hoja 'Ejemplos'.",
        ];

        return new ArchivoGenerado("plantilla-inventario.xlsx", excel.Plantilla(columnas, ejemplos, instrucciones));
    }
}

/// <summary>
/// RF-IMP-02/03: sube el archivo, reconoce las columnas y deja la vista previa con el resultado de
/// cada fila. No toca el catálogo ni el inventario.
/// </summary>
public sealed class SubirImportacionHandler(
    IImportacionDbContext db, ImportacionCatalogo catalogo, ValidadorFilas validador, IArchivosExcel excel,
    ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ImportacionDto>> HandleAsync(SubirImportacionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Falla(ImportacionErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Falla(ImportacionErrores.SinUsuario);

        if (NombreArchivoSubido.Problema(command.NombreArchivo, ".xlsx") is { } nombre)
            return Falla(ImportacionErrores.Archivo($"{nombre} Si es .xls o .csv, guárdelo como .xlsx."));
        if (command.Tamano is 0 or > ImportacionConsultas.MaxBytes)
            return Falla(ImportacionErrores.Archivo("El archivo está vacío o supera 10 MB."));

        var sucursalId = await db.Sucursales
            .Where(s => s.Activa && (command.SucursalId == null ? s.EsPrincipal : s.Id == command.SucursalId))
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (sucursalId is null) return Falla(ImportacionErrores.SucursalNoEncontrada);

        var leida = excel.Leer(command.Archivo, ImportacionConsultas.MaxFilas);
        if (!leida.IsSuccess) return Falla(leida.Error!);
        var hoja = leida.Value;

        var columnas = Columnas.ParaEsquema((await catalogo.PlantillaAsync(ct))?.Atributos ?? []);
        var reconocidas = Columnas.Reconocer(hoja.Encabezados, columnas);
        if (reconocidas.Count == 0) return Falla(ImportacionErrores.SinColumnas);

        ImportacionInventario importacion;
        try { importacion = ImportacionInventario.Crear(tenantId, sucursalId.Value, usuarioId, command.NombreArchivo, clock.GetUtcNow()); }
        catch (DomainException ex) { return Falla(ImportacionErrores.Archivo(ex.Message)); }

        foreach (var (numero, celdas) in hoja.Filas)
        {
            var porClave = new Dictionary<string, Celda>(StringComparer.Ordinal);
            foreach (var (indice, clave) in reconocidas)
            {
                if (indice < celdas.Count && !string.IsNullOrWhiteSpace(celdas[indice].Texto)) porClave[clave] = celdas[indice];
            }
            if (porClave.Count > 0) importacion.AgregarFila(numero, porClave);
        }
        if (importacion.Filas.Count == 0) return Falla(ImportacionErrores.SinFilas);
        importacion.DefinirColumnas(reconocidas.Values);

        await validador.ValidarAsync(importacion, ct);
        db.Importaciones.Add(importacion);
        await db.SaveChangesAsync(ct);

        return Result.Success((await ImportacionConsultas.ObtenerAsync(db, importacion.Id, ct))!);
    }

    private static Result<ImportacionDto> Falla(AppError error) => Result.Failure<ImportacionDto>(error);
}

public sealed class ObtenerImportacionHandler(IImportacionDbContext db)
{
    public async Task<Result<ImportacionDto>> HandleAsync(Guid id, CancellationToken ct) =>
        await ImportacionConsultas.ObtenerAsync(db, id, ct) is { } dto
            ? Result.Success(dto)
            : Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);
}

/// <summary>Historial de importaciones de la empresa, la más reciente primero.</summary>
public sealed class ListarImportacionesHandler(IImportacionDbContext db)
{
    public async Task<Pagina<ImportacionDto>> HandleAsync(int? pagina, int? tamano, CancellationToken ct)
    {
        var (numero, tam) = Paginacion.Normalizar(pagina, tamano);
        var total = await db.Importaciones.CountAsync(ct);
        var items = await db.Importaciones.AsNoTracking()
            .OrderByDescending(i => i.CreadoEn)
            .Skip((numero - 1) * tam).Take(tam)
            .Select(ImportacionConsultas.ADto)
            .ToListAsync(ct);
        return new Pagina<ImportacionDto>(items, numero, tam, total);
    }
}

/// <summary>RF-IMP-03: filas de la vista previa, filtrables por resultado.</summary>
public sealed class ListarFilasHandler(IImportacionDbContext db)
{
    public async Task<Result<Pagina<FilaDto>>> HandleAsync(Guid id, ResultadoFila? resultado, int? pagina, int? tamano, CancellationToken ct)
    {
        if (!await db.Importaciones.AnyAsync(i => i.Id == id, ct))
            return Result.Failure<Pagina<FilaDto>>(ImportacionErrores.NoEncontrada);

        var (numero, tam) = Paginacion.Normalizar(pagina, tamano);
        var filas = db.Filas.AsNoTracking().Where(f => f.ImportacionId == id);
        if (resultado is { } r) filas = filas.Where(f => f.Resultado == r);

        var total = await filas.CountAsync(ct);
        var items = await filas.OrderBy(f => f.NumeroFila).Skip((numero - 1) * tam).Take(tam).ToListAsync(ct);
        return Result.Success(new Pagina<FilaDto>([.. items.Select(ImportacionConsultas.FilaADto)], numero, tam, total));
    }
}

/// <summary>RF-IMP-06: qué hacer con las duplicadas (todas o algunas filas).</summary>
public sealed class ElegirAccionDuplicadosHandler(IImportacionDbContext db, IUnidadDeTrabajo unidad)
{
    public Task<Result<ImportacionDto>> HandleAsync(Guid id, AccionDuplicadosCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unidad.EjecutarAsync(t => ElegirAsync(id, command, t), ct);
    }

    private async Task<Result<ImportacionDto>> ElegirAsync(Guid id, AccionDuplicadosCommand command, CancellationToken ct)
    {
        await db.BloquearImportacionAsync(id, ct);
        var importacion = await ImportacionConsultas.CargarAsync(db, id, ct);
        if (importacion is null) return Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);

        try
        {
            importacion.ValidarEditable();
            var numeros = command.NumerosFila?.ToHashSet();
            var filas = importacion.Filas.Where(f => numeros is null
                ? f.Resultado == ResultadoFila.Duplicada && !f.Procesada
                : numeros.Contains(f.NumeroFila)).ToList();
            if (numeros is not null && filas.Count != numeros.Count)
                return Result.Failure<ImportacionDto>(AppError.NotFound("importacion.fila", "Alguna de esas filas no existe."));

            foreach (var fila in filas) fila.ElegirAccion(command.Accion);
        }
        catch (DomainException ex)
        {
            return Result.Failure<ImportacionDto>(AppError.Validation("importacion.accion", ex.Message));
        }

        await db.SaveChangesAsync(ct);
        return Result.Success((await ImportacionConsultas.ObtenerAsync(db, id, ct))!);
    }
}

/// <summary>RF-IMP-07: vuelve a validar (por ejemplo, después de crear los proveedores que faltaban).</summary>
public sealed class RevalidarImportacionHandler(IImportacionDbContext db, ValidadorFilas validador, IUnidadDeTrabajo unidad)
{
    public Task<Result<ImportacionDto>> HandleAsync(Guid id, CancellationToken ct) => unidad.EjecutarAsync(t => RevalidarAsync(id, t), ct);

    private async Task<Result<ImportacionDto>> RevalidarAsync(Guid id, CancellationToken ct)
    {
        await db.BloquearImportacionAsync(id, ct);
        var importacion = await ImportacionConsultas.CargarAsync(db, id, ct);
        if (importacion is null) return Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);

        try { importacion.ValidarEditable(); }
        catch (DomainException ex) { return Result.Failure<ImportacionDto>(ImportacionErrores.Estado(ex.Message)); }

        await validador.ValidarAsync(importacion, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success((await ImportacionConsultas.ObtenerAsync(db, id, ct))!);
    }
}

public sealed class CancelarImportacionHandler(IImportacionDbContext db, IUnidadDeTrabajo unidad)
{
    public Task<Result<ImportacionDto>> HandleAsync(Guid id, CancellationToken ct) => unidad.EjecutarAsync(t => CancelarAsync(id, t), ct);

    private async Task<Result<ImportacionDto>> CancelarAsync(Guid id, CancellationToken ct)
    {
        await db.BloquearImportacionAsync(id, ct);
        var importacion = await db.Importaciones.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (importacion is null) return Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);

        try { importacion.Cancelar(); }
        catch (DomainException ex) { return Result.Failure<ImportacionDto>(ImportacionErrores.Estado(ex.Message)); }

        await db.SaveChangesAsync(ct);
        return Result.Success((await ImportacionConsultas.ObtenerAsync(db, id, ct))!);
    }
}

/// <summary>
/// RNF-REN-03: deja la importación en la cola y responde de inmediato. Las filas las guarda
/// <see cref="GuardarImportacionHandler"/> en segundo plano; la pantalla consulta el avance.
/// </summary>
public sealed class ConfirmarImportacionHandler(
    IImportacionDbContext db, IUnidadDeTrabajo unidad, IContextoAuditoria quien, AvisoImportaciones aviso)
{
    public async Task<Result<ImportacionDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        if (quien.UsuarioId is not { } usuarioId) return Result.Failure<ImportacionDto>(ImportacionErrores.SinUsuario);

        var resultado = await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearImportacionAsync(id, t);
            var importacion = await db.Importaciones.FirstOrDefaultAsync(i => i.Id == id, t);
            if (importacion is null) return Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);

            try { importacion.Confirmar(usuarioId, quien.Ip); }
            catch (DomainException ex) { return Result.Failure<ImportacionDto>(ImportacionErrores.Estado(ex.Message)); }

            await db.SaveChangesAsync(t);
            return Result.Success((await ImportacionConsultas.ObtenerAsync(db, id, t))!);
        }, ct);

        if (resultado.IsSuccess) aviso.Avisar();
        return resultado;
    }
}

/// <summary>
/// RF-IMP-04/06/08/09: guarda cada fila de una importación confirmada en su propia transacción
/// (producto + kardex + fila): si una falla, queda marcada con el error y las demás siguen. Si se
/// interrumpe, llamarlo otra vez continúa con las filas que faltan. Corre en segundo plano, con la
/// empresa y el usuario que confirmó en <see cref="ContextoTrabajo"/>.
/// </summary>
public sealed partial class GuardarImportacionHandler(
    IImportacionDbContext db, ImportacionCatalogo catalogo, IRegistroMovimientos kardex, IUnidadDeTrabajo unidad,
    INotificador notificador, TimeProvider clock, ILogger<GuardarImportacionHandler> log)
{
    public async Task HandleAsync(Guid id, CancellationToken ct)
    {
        var importacion = await db.Importaciones.AsNoTracking()
            .Where(i => i.Id == id && i.Estado == EstadoImportacion.Procesando)
            .Select(i => new { i.NombreArchivo, i.SucursalId }).FirstOrDefaultAsync(ct);
        if (importacion is null) return; // otro ya la terminó

        var pendientes = await db.Filas.Where(f => f.ImportacionId == id && !f.Procesada)
            .OrderBy(f => f.NumeroFila).Select(f => f.Id).ToListAsync(ct);

        foreach (var filaId in pendientes)
        {
            ct.ThrowIfCancellationRequested();
            var error = await GuardarFilaAsync(filaId, id, importacion.NombreArchivo, importacion.SucursalId, ct);
            unidad.LimpiarSeguimiento();
            if (error is null) continue;

            catalogo.OlvidarCatalogos();
            var fila = await db.Filas.FirstAsync(f => f.Id == filaId, ct);
            fila.MarcarFallida(error);
            await db.SaveChangesAsync(ct);
            unidad.LimpiarSeguimiento();
        }

        await unidad.EjecutarAsync(t => TerminarAsync(id, t), ct);
    }

    /// <summary>
    /// Guarda la fila y devuelve el motivo si no se pudo. Una caída momentánea de la base de datos no es
    /// culpa de la fila: se deja pasar la excepción para retomar la importación más tarde.
    /// </summary>
    private async Task<string?> GuardarFilaAsync(Guid filaId, Guid id, string archivo, Guid sucursalId, CancellationToken ct)
    {
        try
        {
            var resultado = await unidad.EjecutarAsync(t => ProcesarFilaAsync(filaId, id, archivo, sucursalId, t), ct);
            return resultado.IsSuccess ? null : resultado.Error!.Message;
        }
        catch (DbUpdateException ex) when (ex.EsDuplicado())
        {
            return "No se pudo guardar: otra persona creó la misma referencia mientras tanto. Vuelva a importar esa fila.";
        }
#pragma warning disable CA1031 // Una fila que falla no detiene las demás; el detalle técnico queda en el registro del servidor.
        catch (Exception ex) when (ex is not OperationCanceledException && !ex.EsPasajero())
#pragma warning restore CA1031
        {
            FilaFallida(log, ex, filaId, id);
            return ex is DbUpdateException
                ? "No se pudo guardar por un dato que no se admite. Corrija la fila y vuelva a importarla."
                : "No se pudo guardar por un error del sistema. Vuelva a importar esa fila.";
        }
    }

    /// <summary>RF-IMP-09/13: deja el resumen y, en la misma transacción, el aviso de los productos por completar.</summary>
    private async Task<Result<bool>> TerminarAsync(Guid id, CancellationToken ct)
    {
        await db.BloquearImportacionAsync(id, ct);
        var importacion = await db.Importaciones.FirstAsync(i => i.Id == id, ct);
        if (importacion.Estado != EstadoImportacion.Procesando) return Result.Success(true);

        var filas = await db.Filas.AsNoTracking().Where(f => f.ImportacionId == id)
            .Select(f => new { f.Procesada, f.ProductoId, f.Resultado, f.AccionDuplicado }).ToListAsync(ct);
        var actualizados = filas.Count(f => f.Procesada && f.ProductoId != null && f.AccionDuplicado == AccionDuplicado.Actualizar);
        var creados = filas.Count(f => f.Procesada && f.ProductoId != null) - actualizados;
        var omitidos = filas.Count(f => f.Procesada && f.ProductoId == null);
        var fallidos = filas.Count(f => !f.Procesada && f.Resultado != ResultadoFila.Error);
        importacion.Terminar(creados, actualizados, omitidos, fallidos, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);

        var porCompletar = filas.Count(f => f.Procesada && f.ProductoId != null && f.Resultado == ResultadoFila.Pendiente);
        if (porCompletar > 0)
        {
            await notificador.NotificarAsync(new Aviso(EventosNotificacion.ImportacionPendientes, "Productos pendientes por completar",
                $"La importación de {importacion.NombreArchivo} dejó {porCompletar} producto(s) pendientes por completar.")
            {
                EntidadTipo = "importacion",
                EntidadId = id,
                Clave = $"importacion:{id:N}",
            }, ct);
        }
        return Result.Success(true);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo guardar la fila {FilaId} de la importación {ImportacionId}")]
    private static partial void FilaFallida(ILogger logger, Exception ex, Guid filaId, Guid importacionId);

    private async Task<Result<bool>> ProcesarFilaAsync(Guid filaId, Guid importacionId, string archivo, Guid sucursalId, CancellationToken ct)
    {
        await db.BloquearFilaAsync(filaId, ct);
        var fila = await db.Filas.FirstAsync(f => f.Id == filaId, ct);
        if (fila.Procesada) return Result.Success(true);

        // Error u omitida: no se guarda nada, solo queda marcada.
        if (!fila.SeProcesa)
        {
            if (fila.Resultado != ResultadoFila.Error) fila.MarcarProcesada(null, null);
            await db.SaveChangesAsync(ct);
            return Result.Success(true);
        }

        var datos = fila.Datos;
        var referencia = datos.Referencia!;
        Guid? existenteId = null;
        if (fila.AccionDuplicado == AccionDuplicado.Actualizar)
        {
            // Si se repetía dentro del mismo archivo, el producto lo creó una fila anterior.
            existenteId = fila.ProductoExistenteId
                ?? (await catalogo.ProductosPorReferenciaAsync([referencia], ct)).GetValueOrDefault(referencia);
            if (existenteId is null || existenteId == Guid.Empty)
                return Result.Failure<bool>(AppError.NotFound("importacion.fila", "El producto a actualizar no existe."));
        }
        else if (fila.AccionDuplicado == AccionDuplicado.CrearNuevo)
        {
            referencia = await ReferenciaLibreAsync(referencia, ct);
        }

        var guardado = await catalogo.GuardarAsync(new ProductoImportado(
            referencia, datos.Nombre, datos.Descripcion, datos.Categoria, datos.Subcategoria, datos.Marca, datos.UnidadMedida,
            datos.PrecioVenta, datos.Costo, datos.StockMinimo, datos.StockMaximo, datos.Ubicacion, datos.ProveedorId,
            datos.ReferenciaProveedor, datos.Atributos), existenteId, ct);
        if (!guardado.IsSuccess) return Result.Failure<bool>(guardado.Error!);

        // RF-IMP-08: la cantidad entra al kardex. Al actualizar, el stock queda igual a la cantidad del archivo.
        if (datos.Cantidad is { } cantidad && (existenteId is not null || cantidad > 0))
        {
            var solicitud = existenteId is null
                ? new SolicitudMovimiento(guardado.Value.ProductoId, sucursalId, TipoMovimiento.CargaInicial, cantidad,
                    CostoUnitario: datos.Costo, DocumentoTipo: "importacion", DocumentoId: importacionId)
                : new SolicitudMovimiento(guardado.Value.ProductoId, sucursalId, TipoMovimiento.AjusteManual, 0,
                    CantidadFinal: cantidad, DocumentoTipo: "importacion", DocumentoId: importacionId,
                    Motivo: $"Importación de inventario: {archivo}", OmitirSiNoCambia: true);

            var movimiento = await kardex.RegistrarAsync([solicitud], permitirNegativo: false, ct);
            if (!movimiento.IsSuccess) return Result.Failure<bool>(movimiento.Error!);
        }

        fila.MarcarProcesada(guardado.Value.ProductoId, guardado.Value.Estado.ToString().ToLowerInvariant());
        await db.SaveChangesAsync(ct);
        return Result.Success(true);
    }

    /// <summary>RF-IMP-06 "crear como nuevo": la referencia con el primer sufijo libre (-2, -3...).</summary>
    private async Task<string> ReferenciaLibreAsync(string referencia, CancellationToken ct)
    {
        for (var n = 2; ; n++)
        {
            var sufijo = $"-{n}";
            var candidata = (referencia.Length + sufijo.Length > Catalogo.Domain.Producto.MaxReferencia
                ? referencia[..(Catalogo.Domain.Producto.MaxReferencia - sufijo.Length)]
                : referencia) + sufijo;
            if ((await catalogo.ProductosPorReferenciaAsync([candidata], ct)).Count == 0) return candidata;
        }
    }
}

/// <summary>RF-IMP-05/09: Excel con las filas que tuvieron algún problema y por qué.</summary>
public sealed class ReporteImportacionHandler(IImportacionDbContext db, ImportacionCatalogo catalogo, IArchivosExcel excel)
{
    public async Task<Result<ArchivoGenerado>> HandleAsync(Guid id, CancellationToken ct)
    {
        var importacion = await db.Importaciones.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (importacion is null) return Result.Failure<ArchivoGenerado>(ImportacionErrores.NoEncontrada);

        var filas = await db.Filas.AsNoTracking()
            .Where(f => f.ImportacionId == id && (f.Resultado != ResultadoFila.Ok || f.ErrorProceso != null))
            .OrderBy(f => f.NumeroFila).ToListAsync(ct);

        var columnas = Columnas.ParaEsquema((await catalogo.PlantillaAsync(ct))?.Atributos ?? [])
            .Where(c => filas.Any(f => f.Celdas.ContainsKey(c.Clave))).ToList();

        var encabezados = new List<string> { "Fila", "Resultado", "Acción", "Campos faltantes", "Observaciones" };
        encabezados.AddRange(columnas.Select(c => c.Titulo));

        var datos = filas.Select(f =>
        {
            var celdas = new List<string>
            {
                f.NumeroFila.ToString(System.Globalization.CultureInfo.InvariantCulture),
                f.Resultado.ToString().ToLowerInvariant(),
                f.AccionDuplicado?.ToString().ToLowerInvariant() ?? "",
                string.Join(", ", f.Datos.CamposFaltantes),
                string.Join(" | ", f.ErrorProceso is null ? f.Observaciones : f.Observaciones.Prepend("Al guardar: " + f.ErrorProceso)),
            };
            celdas.AddRange(columnas.Select(c => f.Celdas.TryGetValue(c.Clave, out var celda) ? celda.Texto : ""));
            return (IReadOnlyList<string>)celdas;
        }).ToList();

        var nombre = $"reporte-{Path.GetFileNameWithoutExtension(importacion.NombreArchivo)}.xlsx";
        return Result.Success(new ArchivoGenerado(nombre, excel.Reporte(encabezados, datos)));
    }
}
