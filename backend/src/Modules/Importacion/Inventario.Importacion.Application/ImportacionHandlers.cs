using Inventario.Catalogo.Application;
using Inventario.Existencias.Application;
using Inventario.Existencias.Domain;
using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Importacion.Application;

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

        var sucursalId = command.SucursalId
            ?? await db.Sucursales.Where(s => s.EsPrincipal && s.Activa).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (sucursalId is null || !await db.Sucursales.AnyAsync(s => s.Id == sucursalId && s.Activa, ct))
            return Falla(ImportacionErrores.SucursalNoEncontrada);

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
public sealed class ElegirAccionDuplicadosHandler(IImportacionDbContext db)
{
    public async Task<Result<ImportacionDto>> HandleAsync(Guid id, AccionDuplicadosCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var importacion = await ImportacionConsultas.CargarAsync(db, id, ct);
        if (importacion is null) return Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);

        try
        {
            importacion.ValidarEditable();
            var numeros = command.NumerosFila?.ToHashSet();
            var filas = importacion.Filas.Where(f => numeros is null
                ? f.Resultado == ResultadoFila.Duplicada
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
public sealed class RevalidarImportacionHandler(IImportacionDbContext db, ValidadorFilas validador)
{
    public async Task<Result<ImportacionDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var importacion = await ImportacionConsultas.CargarAsync(db, id, ct);
        if (importacion is null) return Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);

        try { importacion.ValidarEditable(); }
        catch (DomainException ex) { return Result.Failure<ImportacionDto>(ImportacionErrores.Estado(ex.Message)); }

        await validador.ValidarAsync(importacion, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success((await ImportacionConsultas.ObtenerAsync(db, id, ct))!);
    }
}

public sealed class CancelarImportacionHandler(IImportacionDbContext db)
{
    public async Task<Result<ImportacionDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var importacion = await db.Importaciones.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (importacion is null) return Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);

        try { importacion.Cancelar(); }
        catch (DomainException ex) { return Result.Failure<ImportacionDto>(ImportacionErrores.Estado(ex.Message)); }

        await db.SaveChangesAsync(ct);
        return Result.Success((await ImportacionConsultas.ObtenerAsync(db, id, ct))!);
    }
}

/// <summary>
/// RF-IMP-04/06/08/09: guarda cada fila en su propia transacción (producto + kardex + fila): si
/// una falla, queda marcada con el error y las demás siguen. Si el proceso se interrumpe,
/// confirmar de nuevo continúa con las filas que faltan.
/// </summary>
public sealed class ConfirmarImportacionHandler(
    IImportacionDbContext db, ImportacionCatalogo catalogo, IRegistroMovimientos kardex, IUnidadDeTrabajo unidad,
    INotificador notificador, TimeProvider clock)
{
    public async Task<Result<ImportacionDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var importacion = await db.Importaciones.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (importacion is null) return Result.Failure<ImportacionDto>(ImportacionErrores.NoEncontrada);

        try { importacion.IniciarProceso(); }
        catch (DomainException ex) { return Result.Failure<ImportacionDto>(ImportacionErrores.Estado(ex.Message)); }
        await db.SaveChangesAsync(ct);

        var (archivo, sucursalId) = (importacion.NombreArchivo, importacion.SucursalId);
        var pendientes = await db.Filas.Where(f => f.ImportacionId == id && !f.Procesada)
            .OrderBy(f => f.NumeroFila).Select(f => f.Id).ToListAsync(ct);

        foreach (var filaId in pendientes)
        {
            string? error;
            try
            {
                var resultado = await unidad.EjecutarAsync(t => ProcesarFilaAsync(filaId, id, archivo, sucursalId, t), ct);
                error = resultado.IsSuccess ? null : resultado.Error!.Message;
            }
            catch (DbUpdateException ex)
            {
                // El detalle técnico queda en el registro del servidor; a la persona se le dice qué hacer.
                error = ex.EsDuplicado()
                    ? "No se pudo guardar: otra persona creó la misma referencia mientras tanto. Confirme de nuevo."
                    : "No se pudo guardar por un dato que no se admite. Corrija la fila y confirme de nuevo.";
            }
            unidad.LimpiarSeguimiento();
            if (error is null) continue;

            catalogo.OlvidarCatalogos();
            var fila = await db.Filas.FirstAsync(f => f.Id == filaId, ct);
            fila.MarcarFallida(error);
            await db.SaveChangesAsync(ct);
            unidad.LimpiarSeguimiento();
        }

        // RF-IMP-09: resumen final.
        var filas = await db.Filas.AsNoTracking().Where(f => f.ImportacionId == id)
            .Select(f => new { f.Procesada, f.ProductoId, f.Resultado, f.AccionDuplicado, f.ErrorProceso }).ToListAsync(ct);
        var actualizados = filas.Count(f => f.Procesada && f.ProductoId != null && f.AccionDuplicado == AccionDuplicado.Actualizar);
        var creados = filas.Count(f => f.Procesada && f.ProductoId != null) - actualizados;
        var omitidos = filas.Count(f => f.Procesada && f.ProductoId == null);
        var fallidos = filas.Count(f => !f.Procesada && f.Resultado != ResultadoFila.Error);

        importacion = await db.Importaciones.FirstAsync(i => i.Id == id, ct);
        importacion.Terminar(creados, actualizados, omitidos, fallidos, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);

        // RF-IMP-13: los productos que quedaron pendientes por completar se avisan al Dueño (una vez por importación).
        var pendientesPorCompletar = filas.Count(f => f.Procesada && f.ProductoId != null && f.Resultado == ResultadoFila.Pendiente);
        if (pendientesPorCompletar > 0)
        {
            await notificador.NotificarAsync(new Aviso(EventosNotificacion.ImportacionPendientes, "Productos pendientes por completar",
                $"La importación de {importacion.NombreArchivo} dejó {pendientesPorCompletar} producto(s) pendientes por completar.")
            {
                EntidadTipo = "importacion",
                EntidadId = id,
                Clave = $"importacion:{id:N}",
            }, ct);
        }

        return Result.Success((await ImportacionConsultas.ObtenerAsync(db, id, ct))!);
    }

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
