using System.Linq.Expressions;
using System.Text.Json;
using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

/// <summary>
/// Producto como lo ve el usuario. Stock es el total de todas las sucursales (RF-INV-03).
/// Costo y margen llegan en null si el usuario no tiene el permiso de ver costos
/// (RF-CAT-09: el vendedor no ve costo ni margen).
/// </summary>
/// <param name="Version">Se devuelve al editar: así no se pisa lo que otra persona cambió mientras tanto.</param>
public sealed record ProductoDto(
    Guid Id,
    string Referencia,
    string? Nombre,
    string? Descripcion,
    Guid? CategoriaId,
    string? CategoriaNombre,
    Guid? MarcaId,
    string? MarcaNombre,
    string UnidadMedida,
    decimal? PrecioVenta,
    decimal? Costo,
    decimal? MargenPct,
    decimal StockMinimo,
    decimal? StockMaximo,
    string? Ubicacion,
    EstadoProducto Estado,
    decimal Stock,
    string[] CamposFaltantes,
    IReadOnlyDictionary<string, JsonElement> Atributos,
    Guid? ProveedorPrincipalId,
    string? ProveedorPrincipalNombre,
    DateTimeOffset CreadoEn,
    DateTimeOffset? ActualizadoEn,
    DateTimeOffset Version);

/// <param name="PuedeVerCostos">Si es false, el costo enviado se ignora y se conserva el actual.</param>
/// <param name="Proveedores">Solo al crear: proveedores iniciales. Después se manejan aparte.</param>
/// <param name="Atributos">Atributos de la plantilla de industria. Al editar, null los deja como estaban.</param>
/// <param name="Version">Obligatoria al editar: la versión del producto que se leyó.</param>
public sealed record ProductoCommand(
    DatosProducto Datos, decimal? PrecioVenta, decimal? Costo, bool PuedeVerCostos,
    IReadOnlyList<CondicionesProveedor>? Proveedores = null,
    IReadOnlyDictionary<string, JsonElement>? Atributos = null,
    DateTimeOffset? Version = null);

public sealed record ListarProductosQuery(
    string? Buscar, Guid? CategoriaId, Guid? MarcaId, EstadoProducto? Estado, int? Pagina, int? Tamano, bool VerCostos, bool Exportar = false);

public sealed record HistorialPrecioDto(
    Guid Id, decimal? PrecioAnterior, decimal? PrecioNuevo, decimal? CostoAnterior, decimal? CostoNuevo,
    OrigenPrecio Origen, Guid? UsuarioId, DateTimeOffset Fecha);

internal static class ProductoConsultas
{
    /// <summary>Proyección a <see cref="ProductoDto"/> (EF Core la traduce a un solo SELECT).</summary>
    public static Expression<Func<Producto, ProductoDto>> ADto(ICatalogoDbContext db, bool verCostos) => p =>
        new ProductoDto(
            p.Id, p.Referencia, p.Nombre, p.Descripcion,
            p.CategoriaId, db.Categorias.Where(c => c.Id == p.CategoriaId).Select(c => c.Nombre).FirstOrDefault(),
            p.MarcaId, db.Marcas.Where(m => m.Id == p.MarcaId).Select(m => m.Nombre).FirstOrDefault(),
            p.UnidadMedida, p.PrecioVenta,
            verCostos ? p.CostoPromedio : null,
            verCostos && p.PrecioVenta > 0 && p.CostoPromedio != null
                ? (decimal?)Math.Round((p.PrecioVenta.Value - p.CostoPromedio.Value) * 100 / p.PrecioVenta.Value, 2)
                : null,
            p.StockMinimo, p.StockMaximo, p.Ubicacion, p.Estado,
            db.Existencias.Where(e => e.ProductoId == p.Id).Sum(e => (decimal?)e.Cantidad) ?? 0,
            p.CamposFaltantes, p.Atributos,
            p.Proveedores.Where(pp => pp.EsPrincipal).Select(pp => (Guid?)pp.ProveedorId).FirstOrDefault(),
            db.Proveedores.Where(pr => p.Proveedores.Any(pp => pp.EsPrincipal && pp.ProveedorId == pr.Id))
                .Select(pr => pr.Nombre).FirstOrDefault(),
            p.CreadoEn, p.ActualizadoEn, p.ActualizadoEn ?? p.CreadoEn);

    public static Task<ProductoDto> ObtenerAsync(ICatalogoDbContext db, Guid id, bool verCostos, CancellationToken ct) =>
        db.Productos.AsNoTracking().Where(p => p.Id == id).Select(ADto(db, verCostos)).FirstAsync(ct);

    /// <summary>Valida referencia única, y que la categoría y la marca sean de la misma empresa.</summary>
    public static async Task<AppError?> ValidarAsync(
        ICatalogoDbContext db, Guid tenantId, Guid? productoId, DatosProducto datos, CancellationToken ct)
    {
        string referencia;
        try { referencia = Producto.NormalizarReferencia(datos.Referencia); }
        catch (DomainException ex) { return CatalogoErrores.Datos("producto", ex); }

        if (await db.Productos.AnyAsync(p => p.TenantId == tenantId && p.Referencia == referencia && p.Id != productoId, ct))
            return CatalogoErrores.ReferenciaEnUso(referencia);

        if (datos.CategoriaId is { } categoriaId &&
            !await db.Categorias.AnyAsync(c => c.Id == categoriaId && c.TenantId == tenantId, ct))
            return CatalogoErrores.CategoriaNoEncontrada;

        if (datos.MarcaId is { } marcaId &&
            !await db.Marcas.AnyAsync(m => m.Id == marcaId && m.TenantId == tenantId, ct))
            return CatalogoErrores.MarcaNoEncontrada;

        return null;
    }
}

/// <summary>
/// RF-CAT-01: crea un producto. Si le faltan nombre, precio, costo o categoría queda en estado
/// pendiente (bandeja de pendientes) en vez de rechazarse.
/// </summary>
public sealed class CrearProductoHandler(
    ICatalogoDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ProductoDto>> HandleAsync(ProductoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ProductoDto>(CatalogoErrores.SinEmpresa);

        if (await ProductoConsultas.ValidarAsync(db, tenantId, null, command.Datos, ct) is { } error)
            return Result.Failure<ProductoDto>(error);

        var ahora = clock.GetUtcNow();
        try
        {
            var producto = Producto.Crear(tenantId, command.Datos, usuario.UsuarioId, ahora);
            var costo = command.PuedeVerCostos ? command.Costo : null;
            var historial = producto.CambiarPrecios(command.PrecioVenta, costo, OrigenPrecio.Manual, usuario.UsuarioId, ahora);
            if (command.Atributos is { Count: > 0 })
                producto.DefinirAtributos(await PlantillaEmpresa.EsquemaAsync(db, tenantId, ct), command.Atributos, ahora);

            foreach (var condiciones in command.Proveedores ?? [])
            {
                if (await AsignacionProveedores.AsignarAsync(db, producto, condiciones, command.PuedeVerCostos, ahora, ct) is { } errorProveedor)
                    return Result.Failure<ProductoDto>(errorProveedor);
            }

            db.Productos.Add(producto);
            if (historial is not null) db.HistorialPrecios.Add(historial);
            await db.SaveChangesAsync(ct);

            return Result.Success(await ProductoConsultas.ObtenerAsync(db, producto.Id, command.PuedeVerCostos, ct));
        }
        catch (DomainException ex)
        {
            return Result.Failure<ProductoDto>(CatalogoErrores.Datos("producto", ex));
        }
    }
}

/// <summary>
/// RF-CAT-01 y RF-CAT-07: edita el producto; si cambian precio o costo queda en el historial. El
/// formulario guarda todos los campos, así que si el producto cambió después de abrirlo no se guarda
/// nada (D-39): se perdería lo que hizo otra persona o el costo que dejó una recepción.
/// </summary>
public sealed class ActualizarProductoHandler(
    ICatalogoDbContext db, IUsuarioActual usuario, IUnidadDeTrabajo unidad, INotificador notificador, TimeProvider clock)
{
    public async Task<Result<ProductoDto>> HandleAsync(Guid id, ProductoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await unidad.EjecutarAsync(async ct2 =>
        {
            // Se bloquea antes de leer: de dos guardados al mismo tiempo, el segundo ya ve el cambio del primero.
            await db.BloquearProductosAsync([id], ct2);
            var producto = await db.Productos.Include(p => p.Proveedores).FirstOrDefaultAsync(p => p.Id == id, ct2);
            if (producto is null) return Result.Failure<ProductoDto>(CatalogoErrores.ProductoNoEncontrado);
            if (command.Version is not { } version) return Result.Failure<ProductoDto>(CatalogoErrores.FaltaVersion);
            if (version != producto.Version) return Result.Failure<ProductoDto>(CatalogoErrores.ProductoCambiado);

            if (await ProductoConsultas.ValidarAsync(db, producto.TenantId, producto.Id, command.Datos, ct2) is { } error)
                return Result.Failure<ProductoDto>(error);

            var esquema = command.Atributos is null ? null : await PlantillaEmpresa.EsquemaAsync(db, producto.TenantId, ct2);
            var antes = AvisoProducto.Foto(producto);
            var ahora = clock.GetUtcNow();
            try
            {
                producto.Actualizar(command.Datos, ahora);
                if (esquema is not null) producto.DefinirAtributos(esquema, command.Atributos, ahora);
                var costo = command.PuedeVerCostos ? command.Costo : producto.CostoPromedio;
                var historial = producto.CambiarPrecios(command.PrecioVenta, costo, OrigenPrecio.Manual, usuario.UsuarioId, ahora);
                if (historial is not null) db.HistorialPrecios.Add(historial);
            }
            catch (DomainException ex)
            {
                return Result.Failure<ProductoDto>(CatalogoErrores.Datos("producto", ex));
            }

            await db.SaveChangesAsync(ct2);
            await AvisoProducto.NotificarAsync(notificador, antes, producto, ct2);
            return Result.Success(await ProductoConsultas.ObtenerAsync(db, producto.Id, command.PuedeVerCostos, ct2));
        }, ct);
    }
}

/// <summary>Inactivar retira el producto del catálogo sin borrarlo; activar lo devuelve (o a pendientes).</summary>
public sealed class CambiarEstadoProductoHandler(
    ICatalogoDbContext db, IUnidadDeTrabajo unidad, INotificador notificador, TimeProvider clock)
{
    public async Task<Result<ProductoDto>> HandleAsync(Guid id, bool activo, bool verCostos, CancellationToken ct)
    {
        var producto = await db.Productos.Include(p => p.Proveedores).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (producto is null) return Result.Failure<ProductoDto>(CatalogoErrores.ProductoNoEncontrado);

        var antes = AvisoProducto.Foto(producto);
        if (activo) producto.Activar(clock.GetUtcNow());
        else producto.Inactivar(clock.GetUtcNow());

        return await unidad.EjecutarAsync(async ct2 =>
        {
            await db.SaveChangesAsync(ct2);
            await AvisoProducto.NotificarAsync(notificador, antes, producto, ct2);
            return Result.Success(await ProductoConsultas.ObtenerAsync(db, producto.Id, verCostos, ct2));
        }, ct);
    }
}

/// <summary>RF-CAT-08: cambiar precio, nombre o estado de un producto avisa a los vendedores.</summary>
internal static class AvisoProducto
{
    public sealed record Datos(string? Nombre, decimal? Precio, EstadoProducto Estado);

    public static Datos Foto(Producto producto) => new(producto.Nombre, producto.PrecioVenta, producto.Estado);

    public static async Task NotificarAsync(INotificador notificador, Datos antes, Producto producto, CancellationToken ct)
    {
        var cambios = new List<string>();
        if (antes.Nombre != producto.Nombre) cambios.Add($"nombre: {producto.Nombre ?? "(sin nombre)"}");
        if (antes.Precio != producto.PrecioVenta)
        {
            cambios.Add($"precio: {(antes.Precio is { } a ? Formato.Pesos(a) : "sin precio")} → "
                + (producto.PrecioVenta is { } p ? Formato.Pesos(p) : "sin precio"));
        }
        if (antes.Estado != producto.Estado) cambios.Add($"estado: {Estado(producto.Estado)}");
        if (cambios.Count == 0) return;

        await notificador.NotificarAsync(new Aviso(EventosNotificacion.ProductoModificado, "Cambio en un producto",
            $"{producto.Referencia} {producto.Nombre}".TrimEnd() + " — " + string.Join("; ", cambios) + ".")
        {
            EntidadTipo = "producto",
            EntidadId = producto.Id,
        }, ct);
    }

    private static string Estado(EstadoProducto estado) => estado switch
    {
        EstadoProducto.Activo => "activo",
        EstadoProducto.Pendiente => "pendiente por completar",
        _ => "inactivo",
    };
}

public sealed class ObtenerProductoHandler(ICatalogoDbContext db)
{
    public async Task<Result<ProductoDto>> HandleAsync(Guid id, bool verCostos, CancellationToken ct)
    {
        var producto = await db.Productos.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(ProductoConsultas.ADto(db, verCostos))
            .FirstOrDefaultAsync(ct);

        return producto is null
            ? Result.Failure<ProductoDto>(CatalogoErrores.ProductoNoEncontrado)
            : Result.Success(producto);
    }
}

/// <summary>
/// RF-CAT-04 (búsqueda básica): por referencia o nombre, categoría (incluye sus subcategorías),
/// marca y estado. La búsqueda tolerante a errores de tipeo llega en una parte siguiente.
/// </summary>
public sealed class ListarProductosHandler(ICatalogoDbContext db)
{
    public async Task<Pagina<ProductoDto>> HandleAsync(ListarProductosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (numero, tamano) = Exportacion.Pagina(query.Pagina, query.Tamano, query.Exportar);

        var consulta = db.Productos.AsNoTracking();

        if (query.Estado is { } estado)
            consulta = consulta.Where(p => p.Estado == estado);

        if (query.MarcaId is { } marcaId)
            consulta = consulta.Where(p => p.MarcaId == marcaId);

        if (query.CategoriaId is { } categoriaId)
            consulta = consulta.Where(p => p.CategoriaId == categoriaId ||
                db.Categorias.Any(c => c.Id == p.CategoriaId && c.CategoriaPadreId == categoriaId));

        if (!string.IsNullOrWhiteSpace(query.Buscar))
        {
            // La referencia ya se guarda en mayúsculas; upper() del nombre lo hace PostgreSQL.
            var texto = query.Buscar.Trim().ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862
            consulta = consulta.Where(p =>
                p.Referencia.Contains(texto) || (p.Nombre != null && p.Nombre.ToUpper().Contains(texto)));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await consulta.CountAsync(ct);
        var items = await consulta
            .OrderBy(p => p.Nombre ?? p.Referencia).ThenBy(p => p.Referencia)
            .Skip((numero - 1) * tamano).Take(tamano)
            .Select(ProductoConsultas.ADto(db, query.VerCostos))
            .ToListAsync(ct);

        return new Pagina<ProductoDto>(items, numero, tamano, total);
    }
}

/// <summary>RF-CAT-07: historial de cambios de precio y costo de un producto (más reciente primero).</summary>
public sealed class ListarHistorialPreciosHandler(ICatalogoDbContext db)
{
    public async Task<Result<List<HistorialPrecioDto>>> HandleAsync(Guid productoId, CancellationToken ct)
    {
        if (!await db.Productos.AnyAsync(p => p.Id == productoId, ct))
            return Result.Failure<List<HistorialPrecioDto>>(CatalogoErrores.ProductoNoEncontrado);

        var historial = await db.HistorialPrecios.AsNoTracking()
            .Where(h => h.ProductoId == productoId)
            .OrderByDescending(h => h.Fecha).ThenByDescending(h => h.Id)
            .Select(h => new HistorialPrecioDto(h.Id, h.PrecioAnterior, h.PrecioNuevo, h.CostoAnterior, h.CostoNuevo,
                h.Origen, h.UsuarioId, h.Fecha))
            .ToListAsync(ct);

        return Result.Success(historial);
    }
}
