using System.Globalization;
using Inventario.Existencias.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Existencias.Application;

/// <param name="SucursalId">Null = la principal.</param>
/// <param name="AsignadoA">Null = quien lo crea.</param>
public sealed record CrearConteoCommand(
    Guid? SucursalId, string? Nombre, AlcanceConteo Alcance, Guid? CategoriaId, string? Ubicacion, List<Guid>? Productos, Guid? AsignadoA);

/// <summary>Lo contado de un producto, por id o por referencia.</summary>
public sealed record CantidadContadaCommand(Guid? ProductoId, string? Referencia, decimal Cantidad);

/// <param name="CantidadSistema">Foto del stock al crear el conteo; solo la ve quien aprueba (el que cuenta no).</param>
public sealed record ConteoLineaDto(
    Guid ProductoId, string Referencia, string? Nombre, string UnidadMedida, string? Ubicacion, decimal? CantidadSistema,
    decimal? CantidadContada, decimal? Diferencia, DateTimeOffset? ContadoEn, Guid? MovimientoAjusteId);

public sealed record ConteoDto(
    Guid Id, string Numero, string Nombre, Guid SucursalId, string SucursalNombre, AlcanceConteo Alcance, EstadoConteo Estado,
    Guid? AsignadoA, string? AsignadoNombre, int Productos, int Contados, int ConDiferencia, DateTimeOffset CreadoEn,
    DateTimeOffset? AprobadoEn, List<ConteoLineaDto> Lineas);

/// <summary>El Excel que sube quien cuenta.</summary>
public sealed record ArchivoConteo(Stream Contenido, string Nombre, long Tamano);

public sealed record ImportacionConteoDto(int Registradas, List<string> Errores);

internal static class ConteosErrores
{
    public static readonly AppError NoEncontrado = AppError.NotFound("conteo.no_encontrado", "El conteo no existe.");

    public static readonly AppError NoAsignado = AppError.Forbidden("conteo.no_asignado", "Este conteo está asignado a otra persona.");

    public static readonly AppError Asignado = AppError.Validation("conteo.asignado", "El usuario asignado no existe o no está activo.");

    public static AppError Datos(string mensaje) => AppError.Validation("conteo.datos", mensaje);

    public static AppError Estado(DomainException ex) => AppError.Conflict("conteo.estado", ex.Message);
}

internal static class LecturaConteos
{
    /// <param name="supervisor">Quien aprueba (inventario.ajustar) ve la foto del sistema y las diferencias.</param>
    public static async Task<ConteoDto> DtoAsync(IExistenciasDbContext db, ConteoInventario c, bool supervisor, CancellationToken ct)
    {
        var ids = c.Detalles.Select(d => d.ProductoId).ToList();
        var productos = await db.Productos.Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Referencia, p.Nombre, p.UnidadMedida, p.Ubicacion }).ToDictionaryAsync(p => p.Id, ct);
        var sucursal = await db.Sucursales.Where(s => s.Id == c.SucursalId).Select(s => s.Nombre).FirstOrDefaultAsync(ct) ?? "";
        var asignado = await db.Usuarios.Where(u => u.Id == c.AsignadoA).Select(u => u.Nombre).FirstOrDefaultAsync(ct);

        var lineas = c.Detalles
            .Select(d =>
            {
                var p = productos.GetValueOrDefault(d.ProductoId);
                return new ConteoLineaDto(d.ProductoId, p?.Referencia ?? "", p?.Nombre, p?.UnidadMedida ?? "", p?.Ubicacion,
                    supervisor ? d.CantidadSistema : null, d.CantidadContada,
                    supervisor && d.CantidadContada is not null ? d.Diferencia : null, d.ContadoEn, d.MovimientoAjusteId);
            })
            .OrderBy(l => l.Ubicacion ?? "").ThenBy(l => l.Referencia, StringComparer.Ordinal).ToList();
        return new ConteoDto(c.Id, c.Numero, c.Nombre, c.SucursalId, sucursal, c.Alcance, c.Estado, c.AsignadoA, asignado,
            c.Detalles.Count, c.Detalles.Count(d => d.CantidadContada is not null), supervisor ? c.Diferencias().Count : 0,
            c.CreadoEn, c.AprobadoEn, lineas);
    }

    /// <summary>El conteo con sus líneas, si el usuario puede verlo (asignado o quien aprueba).</summary>
    public static async Task<Result<ConteoInventario>> ConteoAsync(
        IExistenciasDbContext db, Guid id, Guid usuarioId, bool supervisor, CancellationToken ct)
    {
        var conteo = await db.Conteos.Include(c => c.Detalles).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (conteo is null) return Result.Failure<ConteoInventario>(ConteosErrores.NoEncontrado);
        return supervisor || conteo.PuedeContar(usuarioId) ? Result.Success(conteo) : Result.Failure<ConteoInventario>(ConteosErrores.NoAsignado);
    }

    /// <summary>Productos del conteo por referencia (en mayúsculas, como se guardan).</summary>
    public static async Task<Dictionary<string, Guid>> ReferenciasAsync(IExistenciasDbContext db, ConteoInventario conteo, CancellationToken ct)
    {
        var ids = conteo.Detalles.Select(d => d.ProductoId).ToList();
        return await db.Productos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Referencia.ToUpperInvariant(), p => p.Id, ct);
    }
}

/// <summary>
/// RF-INV-06: el Dueño crea el conteo de una sucursal (todo, una categoría con sus subcategorías, una
/// ubicación o una selección), lo asigna y se toma la foto del stock de cada producto.
/// </summary>
public sealed class CrearConteoHandler(
    IExistenciasDbContext db, IUnidadDeTrabajo unidad, IConsecutivos consecutivos, ITenantContext tenant, IUsuarioActual usuario,
    TimeProvider clock)
{
    public const string Prefijo = "C-";

    public async Task<Result<ConteoDto>> HandleAsync(CrearConteoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ConteoDto>(ExistenciasErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ConteoDto>(ExistenciasErrores.SinUsuario);

        var sucursalId = await db.Sucursales
            .Where(s => s.Activa && (command.SucursalId == null ? s.EsPrincipal : s.Id == command.SucursalId))
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (sucursalId is null) return Result.Failure<ConteoDto>(ConteosErrores.Datos("La sucursal no existe o está inactiva."));
        if (command.AsignadoA is { } asignado && !await db.Usuarios.AnyAsync(u => u.Id == asignado && u.Estado == "activo", ct))
            return Result.Failure<ConteoDto>(ConteosErrores.Asignado);

        var productos = await ProductosAsync(command, ct);
        if (!productos.IsSuccess) return Result.Failure<ConteoDto>(productos.Error!);
        var ids = productos.Value;
        var stock = await db.Existencias.Where(e => e.SucursalId == sucursalId && ids.Contains(e.ProductoId))
            .ToDictionaryAsync(e => e.ProductoId, e => e.Cantidad, ct);

        return await unidad.EjecutarAsync(async t =>
        {
            var numero = await consecutivos.SiguienteAsync(TiposConsecutivo.Conteo, sucursalId.Value, Prefijo, t);
            ConteoInventario conteo;
            try
            {
                conteo = ConteoInventario.Crear(tenantId, sucursalId.Value, numero, command.Nombre, command.Alcance,
                    new FiltroConteo(command.CategoriaId, command.Ubicacion?.Trim(), command.Alcance == AlcanceConteo.Seleccion ? ids : null),
                    usuarioId, command.AsignadoA, [.. ids.Select(id => (id, stock.GetValueOrDefault(id)))], clock.GetUtcNow());
            }
            catch (DomainException ex)
            {
                return Result.Failure<ConteoDto>(ConteosErrores.Datos(ex.Message));
            }
            db.Conteos.Add(conteo);
            await db.SaveChangesAsync(t);
            return Result.Success(await LecturaConteos.DtoAsync(db, conteo, true, t));
        }, ct);
    }

    private async Task<Result<List<Guid>>> ProductosAsync(CrearConteoCommand command, CancellationToken ct)
    {
        var activos = db.Productos.Where(p => p.Estado != "inactivo");
        switch (command.Alcance)
        {
            case AlcanceConteo.Total:
                return Result.Success(await activos.Select(p => p.Id).ToListAsync(ct));
            case AlcanceConteo.Categoria when command.CategoriaId is { } categoriaId:
                var categorias = await db.Categorias.Where(c => c.Id == categoriaId || c.CategoriaPadreId == categoriaId).Select(c => c.Id).ToListAsync(ct);
                return Result.Success(await activos.Where(p => p.CategoriaId != null && categorias.Contains(p.CategoriaId.Value)).Select(p => p.Id).ToListAsync(ct));
            case AlcanceConteo.Ubicacion when !string.IsNullOrWhiteSpace(command.Ubicacion):
                var buscada = Texto.Clave(command.Ubicacion);
                var conUbicacion = await activos.Where(p => p.Ubicacion != null).Select(p => new { p.Id, p.Ubicacion }).ToListAsync(ct);
                return Result.Success(conUbicacion.Where(p => Texto.Clave(p.Ubicacion!) == buscada).Select(p => p.Id).ToList());
            case AlcanceConteo.Seleccion when command.Productos is { Count: > 0 } seleccion:
                var elegidos = seleccion.Distinct().ToList();
                var existentes = await activos.Where(p => elegidos.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
                return existentes.Count == elegidos.Count
                    ? Result.Success(existentes)
                    : Result.Failure<List<Guid>>(ConteosErrores.Datos("Algún producto de la selección no existe o está inactivo."));
            default:
                return Result.Failure<List<Guid>>(ConteosErrores.Datos(
                    "Indique la categoría, la ubicación o los productos según el alcance del conteo."));
        }
    }
}

/// <summary>
/// Conteos de la empresa (el que cuenta ve solo los suyos), el más reciente primero. Sin las líneas: los
/// totales los cuenta la base de datos, porque un conteo del inventario completo tiene miles.
/// </summary>
public sealed class ListarConteosHandler(IExistenciasDbContext db, IUsuarioActual usuario)
{
    public async Task<List<ConteoDto>> HandleAsync(EstadoConteo? estado, bool supervisor, CancellationToken ct)
    {
        var conteos = db.Conteos.AsNoTracking();
        if (!supervisor) conteos = conteos.Where(c => c.AsignadoA == usuario.UsuarioId);
        if (estado is { } e) conteos = conteos.Where(c => c.Estado == e);
        return await conteos.OrderByDescending(c => c.CreadoEn).Take(200)
            .Select(c => new ConteoDto(
                c.Id, c.Numero, c.Nombre, c.SucursalId,
                db.Sucursales.Where(s => s.Id == c.SucursalId).Select(s => s.Nombre).FirstOrDefault() ?? "", c.Alcance, c.Estado, c.AsignadoA,
                db.Usuarios.Where(u => u.Id == c.AsignadoA).Select(u => u.Nombre).FirstOrDefault(),
                c.Detalles.Count, c.Detalles.Count(d => d.CantidadContada != null),
                supervisor ? c.Detalles.Count(d => d.CantidadContada != null && d.CantidadContada != d.CantidadSistema) : 0,
                c.CreadoEn, c.AprobadoEn, new List<ConteoLineaDto>()))
            .ToListAsync(ct);
    }
}

public sealed class ObtenerConteoHandler(IExistenciasDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<ConteoDto>> HandleAsync(Guid id, bool supervisor, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ConteoDto>(ExistenciasErrores.SinUsuario);
        var conteo = await LecturaConteos.ConteoAsync(db, id, usuarioId, supervisor, ct);
        return conteo.IsSuccess ? Result.Success(await LecturaConteos.DtoAsync(db, conteo.Value, supervisor, ct)) : Result.Failure<ConteoDto>(conteo.Error!);
    }
}

/// <summary>RF-INV-07: el asignado registra lo contado (se puede corregir mientras el conteo esté abierto).</summary>
public sealed class RegistrarConteoHandler(IExistenciasDbContext db, IUnidadDeTrabajo unidad, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ConteoDto>> HandleAsync(Guid id, IReadOnlyList<CantidadContadaCommand> cantidades, bool supervisor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cantidades);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ConteoDto>(ExistenciasErrores.SinUsuario);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearConteoAsync(id, t);
            var resultado = await LecturaConteos.ConteoAsync(db, id, usuarioId, supervisor, t);
            if (!resultado.IsSuccess) return Result.Failure<ConteoDto>(resultado.Error!);
            var conteo = resultado.Value;
            var referencias = await LecturaConteos.ReferenciasAsync(db, conteo, t);

            var ahora = clock.GetUtcNow();
            foreach (var c in cantidades)
            {
                var productoId = c.ProductoId ?? (c.Referencia is { } r ? referencias.GetValueOrDefault(r.Trim().ToUpperInvariant()) : Guid.Empty);
                try { conteo.Registrar(productoId, c.Cantidad, usuarioId, ahora); }
                catch (DomainException ex)
                {
                    return Result.Failure<ConteoDto>(conteo.Estado == EstadoConteo.Abierto
                        ? ConteosErrores.Datos($"{c.Referencia ?? c.ProductoId?.ToString()}: {ex.Message}")
                        : ConteosErrores.Estado(ex));
                }
            }
            await db.SaveChangesAsync(t);
            return Result.Success(await LecturaConteos.DtoAsync(db, conteo, supervisor, t));
        }, ct);
    }
}

/// <summary>RF-INV-07: la lista para contar en Excel (sin el stock del sistema), para llenarla y volverla a subir.</summary>
public sealed class ExportarConteoHandler(IExistenciasDbContext db, IUsuarioActual usuario, IGeneradorExcel excel)
{
    public async Task<Result<(string Numero, byte[] Libro)>> HandleAsync(Guid id, bool supervisor, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<(string, byte[])>(ExistenciasErrores.SinUsuario);
        var conteo = await LecturaConteos.ConteoAsync(db, id, usuarioId, supervisor, ct);
        if (!conteo.IsSuccess) return Result.Failure<(string, byte[])>(conteo.Error!);

        var dto = await LecturaConteos.DtoAsync(db, conteo.Value, false, ct);
        var filas = dto.Lineas.Select(l => new object?[] { l.Referencia, l.Nombre, l.UnidadMedida, l.Ubicacion, l.CantidadContada }).ToList();
        return Result.Success((dto.Numero, excel.Libro([new HojaExcel("Conteo", ["Referencia", "Nombre", "Unidad", "Ubicación", "Cantidad contada"], filas)])));
    }
}

/// <summary>
/// RF-INV-07: sube el Excel del conteo lleno. Lee las columnas "Referencia" y "Cantidad contada"
/// (las filas sin cantidad se saltan); lo que no se puede leer vuelve como error con su fila.
/// </summary>
public sealed class ImportarConteoHandler(
    IExistenciasDbContext db, IUnidadDeTrabajo unidad, IUsuarioActual usuario, ILectorExcel lector, TimeProvider clock)
{
    public const int MaxFilas = 20_000;
    public const long MaxBytes = 10 * 1024 * 1024;

    public async Task<Result<ImportacionConteoDto>> HandleAsync(Guid id, ArchivoConteo archivo, bool supervisor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(archivo);
        if (NombreArchivoSubido.Problema(archivo.Nombre, ".xlsx") is { } nombre)
            return Result.Failure<ImportacionConteoDto>(AppError.Validation("excel.archivo", nombre));
        if (archivo.Tamano is 0 or > MaxBytes)
            return Result.Failure<ImportacionConteoDto>(AppError.Validation("excel.archivo", "El archivo está vacío o supera 10 MB."));
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ImportacionConteoDto>(ExistenciasErrores.SinUsuario);

        // El Excel se lee antes de reservar el conteo: es lo que más tarda.
        var tabla = lector.Leer(archivo.Contenido, MaxFilas);
        if (!tabla.IsSuccess) return Result.Failure<ImportacionConteoDto>(tabla.Error!);
        return await unidad.EjecutarAsync(t => RegistrarAsync(id, usuarioId, tabla.Value, supervisor, t), ct);
    }

    private async Task<Result<ImportacionConteoDto>> RegistrarAsync(
        Guid id, Guid usuarioId, TablaExcel tabla, bool supervisor, CancellationToken ct)
    {
        await db.BloquearConteoAsync(id, ct);
        var resultado = await LecturaConteos.ConteoAsync(db, id, usuarioId, supervisor, ct);
        if (!resultado.IsSuccess) return Result.Failure<ImportacionConteoDto>(resultado.Error!);
        var conteo = resultado.Value;
        if (conteo.Estado != EstadoConteo.Abierto)
            return Result.Failure<ImportacionConteoDto>(ConteosErrores.Estado(new DomainException("El conteo ya no está abierto.")));

        var colReferencia = tabla.Columna("Referencia");
        var colCantidad = tabla.Columna("Cantidad contada");
        if (colReferencia < 0 || colCantidad < 0)
            return Result.Failure<ImportacionConteoDto>(ConteosErrores.Datos("El archivo debe tener las columnas \"Referencia\" y \"Cantidad contada\"."));

        var referencias = await LecturaConteos.ReferenciasAsync(db, conteo, ct);
        var ahora = clock.GetUtcNow();
        var registradas = 0;
        var errores = new List<string>();
        foreach (var (numero, celdas) in tabla.Filas)
        {
            var referencia = celdas[colReferencia].Trim().ToUpperInvariant();
            var texto = celdas[colCantidad].Trim();
            if (texto.Length == 0) continue;
            if (!referencias.TryGetValue(referencia, out var productoId))
            {
                errores.Add($"Fila {numero}: la referencia \"{celdas[colReferencia]}\" no está en este conteo.");
                continue;
            }
            if (!decimal.TryParse(texto.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var cantidad))
            {
                errores.Add($"Fila {numero}: la cantidad \"{texto}\" no es un número.");
                continue;
            }
            try
            {
                conteo.Registrar(productoId, cantidad, usuarioId, ahora);
                registradas++;
            }
            catch (DomainException ex)
            {
                errores.Add($"Fila {numero}: {ex.Message}");
            }
        }
        await db.SaveChangesAsync(ct);
        return Result.Success(new ImportacionConteoDto(registradas, errores));
    }
}

/// <summary>Terminar (el que cuenta), reabrir o cancelar (quien aprueba).</summary>
public sealed class CambiarEstadoConteoHandler(IExistenciasDbContext db, IUnidadDeTrabajo unidad, IUsuarioActual usuario)
{
    public enum Accion
    {
        Terminar,
        Reabrir,
        Cancelar,
    }

    public async Task<Result<ConteoDto>> HandleAsync(Guid id, Accion accion, bool supervisor, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ConteoDto>(ExistenciasErrores.SinUsuario);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearConteoAsync(id, t);
            var resultado = await LecturaConteos.ConteoAsync(db, id, usuarioId, supervisor, t);
            if (!resultado.IsSuccess) return Result.Failure<ConteoDto>(resultado.Error!);
            var conteo = resultado.Value;

            try
            {
                switch (accion)
                {
                    case Accion.Terminar: conteo.Terminar(); break;
                    case Accion.Reabrir: conteo.Reabrir(); break;
                    default: conteo.Cancelar(); break;
                }
            }
            catch (DomainException ex)
            {
                return Result.Failure<ConteoDto>(ConteosErrores.Estado(ex));
            }
            await db.SaveChangesAsync(t);
            return Result.Success(await LecturaConteos.DtoAsync(db, conteo, supervisor, t));
        }, ct);
    }
}

/// <summary>
/// RF-INV-08: el Dueño aprueba las diferencias. Cada una entra al kardex como ajuste de conteo por
/// (contado − foto): así se respetan las ventas y entradas que hubo mientras se contaba. Si un ajuste
/// dejaría stock negativo, no se aprueba nada.
/// </summary>
public sealed class AprobarConteoHandler(IExistenciasDbContext db, IRegistroMovimientos registro, IUnidadDeTrabajo unidad, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ConteoDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ConteoDto>(ExistenciasErrores.SinUsuario);
        return await unidad.EjecutarAsync(async t =>
        {
            await db.BloquearConteoAsync(id, t);
            var resultado = await LecturaConteos.ConteoAsync(db, id, usuarioId, true, t);
            if (!resultado.IsSuccess) return Result.Failure<ConteoDto>(resultado.Error!);
            var conteo = resultado.Value;
            if (conteo.Estado != EstadoConteo.EnRevision)
                return Result.Failure<ConteoDto>(ConteosErrores.Estado(new DomainException("Solo se aprueba un conteo en revisión.")));

            var solicitudes = conteo.Diferencias()
                .Select(d => new SolicitudMovimiento(d.ProductoId, conteo.SucursalId, TipoMovimiento.AjusteConteo, d.Diferencia,
                    DocumentoTipo: "conteo", DocumentoId: conteo.Id, Motivo: $"Conteo {conteo.Numero}"))
                .ToList();
            var movimientos = new Dictionary<Guid, Guid>();
            if (solicitudes.Count > 0)
            {
                var registrados = await registro.RegistrarAsync(solicitudes, permitirNegativo: false, t);
                if (!registrados.IsSuccess) return Result.Failure<ConteoDto>(registrados.Error!);
                foreach (var m in registrados.Value) movimientos[m.ProductoId] = m.Id;
            }

            conteo.Aprobar(usuarioId, movimientos, clock.GetUtcNow());
            await db.SaveChangesAsync(t);
            return Result.Success(await LecturaConteos.DtoAsync(db, conteo, true, t));
        }, ct);
    }
}
