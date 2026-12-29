using System.Text.Json;
using Inventario.Catalogo.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

/// <summary>
/// Un producto tal como viene de una fila del Excel, ya limpio. Categoría, subcategoría y marca
/// llegan por nombre; los valores vacíos son null.
/// </summary>
public sealed record ProductoImportado(
    string Referencia,
    string? Nombre,
    string? Descripcion,
    string? Categoria,
    string? Subcategoria,
    string? Marca,
    string? UnidadMedida,
    decimal? PrecioVenta,
    decimal? Costo,
    decimal? StockMinimo,
    decimal? StockMaximo,
    string? Ubicacion,
    Guid? ProveedorId,
    string? ReferenciaProveedor,
    IReadOnlyDictionary<string, JsonElement> Atributos);

public sealed record ProductoGuardado(Guid ProductoId, EstadoProducto Estado, string[] CamposFaltantes);

public sealed record ProveedorEncontrado(Guid Id, string Nombre, bool Activo);

/// <summary>
/// Lo que el módulo Importación necesita del Catálogo (RF-IMP-03 a 08). Vive aquí para que las
/// reglas del producto sigan en un solo lugar. Guarda en el DbContext del Catálogo; quien llama
/// lo envuelve en una <see cref="IUnidadDeTrabajo"/> junto con el kardex y la fila importada.
/// </summary>
public sealed class ImportacionCatalogo(ICatalogoDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    private const int TamanoLote = 1000;

    // Categorías y marcas por clave sin tildes ni mayúsculas, cargadas una vez por petición.
    private Dictionary<(Guid? Padre, string Clave), Categoria>? _categorias;
    private Dictionary<string, Marca>? _marcas;
    private IReadOnlyList<DefinicionAtributo>? _esquema;

    public async Task<PlantillaCatalogoDto?> PlantillaAsync(CancellationToken ct) =>
        tenant.TenantId is { } tenantId ? await PlantillaEmpresa.ObtenerAsync(db, tenantId, ct) : null;

    /// <summary>Productos que ya existen con alguna de esas referencias (ya normalizadas en mayúsculas).</summary>
    public async Task<Dictionary<string, Guid>> ProductosPorReferenciaAsync(IReadOnlyCollection<string> referencias, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(referencias);
        var resultado = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var lote in referencias.Distinct(StringComparer.Ordinal).Chunk(TamanoLote))
        {
            var encontrados = await db.Productos.AsNoTracking()
                .Where(p => lote.Contains(p.Referencia))
                .Select(p => new { p.Referencia, p.Id })
                .ToListAsync(ct);
            foreach (var p in encontrados) resultado[p.Referencia] = p.Id;
        }
        return resultado;
    }

    /// <summary>De esos productos, los que están inactivos.</summary>
    public async Task<HashSet<Guid>> InactivosAsync(IReadOnlyCollection<Guid> productos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(productos);
        var resultado = new HashSet<Guid>();
        foreach (var lote in productos.Chunk(TamanoLote))
            resultado.UnionWith(await db.Productos.Where(p => lote.Contains(p.Id) && p.Estado == EstadoProducto.Inactivo).Select(p => p.Id).ToListAsync(ct));
        return resultado;
    }

    /// <summary>RF-IMP-07: proveedores de la empresa por código/alias y por nombre (claves sin tildes ni mayúsculas).</summary>
    public async Task<Dictionary<string, ProveedorEncontrado>> ProveedoresAsync(CancellationToken ct)
    {
        var proveedores = await db.Proveedores.Select(p => new { p.Id, p.Codigo, p.Nombre, p.Activo }).ToListAsync(ct);
        var resultado = new Dictionary<string, ProveedorEncontrado>(StringComparer.Ordinal);
        // El código manda sobre el nombre: se cargan primero los nombres y luego los códigos los reemplazan.
        foreach (var p in proveedores) resultado.TryAdd(Texto.Clave(p.Nombre), new ProveedorEncontrado(p.Id, p.Nombre, p.Activo));
        foreach (var p in proveedores.Where(p => p.Codigo is not null))
            resultado[Texto.Clave(p.Codigo!)] = new ProveedorEncontrado(p.Id, p.Nombre, p.Activo);
        return resultado;
    }

    /// <summary>Claves de las categorías principales y de las marcas que ya existen (para avisar cuáles se crearán).</summary>
    public async Task<(HashSet<string> Categorias, HashSet<string> Marcas)> NombresExistentesAsync(CancellationToken ct)
    {
        await CargarCatalogosAsync(ct);
        return (_categorias!.Keys.Where(k => k.Padre is null).Select(k => k.Clave).ToHashSet(StringComparer.Ordinal),
            _marcas!.Keys.ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>
    /// Crea el producto o, si se indica uno existente, lo actualiza solo con los datos que trae la
    /// fila (lo vacío no borra nada). Categorías y marcas que no existen se crean. El precio y el
    /// costo quedan en el historial con origen importación.
    /// </summary>
    public async Task<Result<ProductoGuardado>> GuardarAsync(ProductoImportado datos, Guid? productoExistenteId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ProductoGuardado>(CatalogoErrores.SinEmpresa);
        var ahora = clock.GetUtcNow();

        try
        {
            var categoriaId = await CategoriaAsync(tenantId, datos.Categoria, datos.Subcategoria, ct);
            var marcaId = await MarcaAsync(tenantId, datos.Marca, ct);
            _esquema ??= await PlantillaEmpresa.EsquemaAsync(db, tenantId, ct);

            Producto producto;
            if (productoExistenteId is { } existenteId)
            {
                producto = await db.Productos.Include(p => p.Proveedores).FirstOrDefaultAsync(p => p.Id == existenteId, ct)
                    ?? throw new DomainException("El producto a actualizar ya no existe.");
                // Pedir que el Excel actualice un producto inactivo es volver a tenerlo en el inventario.
                if (producto.Estado == EstadoProducto.Inactivo) producto.Activar(ahora);

                producto.Actualizar(new DatosProducto(
                    producto.Referencia,
                    datos.Nombre ?? producto.Nombre,
                    datos.Descripcion ?? producto.Descripcion,
                    categoriaId ?? producto.CategoriaId,
                    marcaId ?? producto.MarcaId,
                    datos.UnidadMedida ?? producto.UnidadMedida,
                    datos.StockMinimo ?? producto.StockMinimo,
                    datos.StockMaximo ?? producto.StockMaximo,
                    datos.Ubicacion ?? producto.Ubicacion), ahora);

                var historial = producto.CambiarPrecios(datos.PrecioVenta ?? producto.PrecioVenta, datos.Costo ?? producto.CostoPromedio,
                    OrigenPrecio.Importacion, usuario.UsuarioId, ahora);
                if (historial is not null) db.HistorialPrecios.Add(historial);

                if (datos.Atributos.Count > 0)
                {
                    var combinados = new Dictionary<string, JsonElement>(producto.Atributos, StringComparer.Ordinal);
                    foreach (var (clave, valor) in datos.Atributos) combinados[clave] = valor;
                    producto.DefinirAtributos(_esquema, combinados, ahora);
                }
            }
            else
            {
                producto = Producto.Crear(tenantId, new DatosProducto(
                    datos.Referencia, datos.Nombre, datos.Descripcion, categoriaId, marcaId, datos.UnidadMedida,
                    datos.StockMinimo ?? 0, datos.StockMaximo, datos.Ubicacion), usuario.UsuarioId, ahora);

                var historial = producto.CambiarPrecios(datos.PrecioVenta, datos.Costo, OrigenPrecio.Importacion, usuario.UsuarioId, ahora);
                if (datos.Atributos.Count > 0) producto.DefinirAtributos(_esquema, datos.Atributos, ahora);
                db.Productos.Add(producto);
                if (historial is not null) db.HistorialPrecios.Add(historial);
            }

            if (datos.ProveedorId is { } proveedorId)
            {
                var condiciones = new CondicionesProveedor(proveedorId, datos.ReferenciaProveedor, datos.Costo);
                if (await AsignacionProveedores.AsignarAsync(db, producto, condiciones, puedeVerCostos: true, ahora, ct) is { } error)
                    return Result.Failure<ProductoGuardado>(error);
            }

            await db.SaveChangesAsync(ct);
            return Result.Success(new ProductoGuardado(producto.Id, producto.Estado, producto.CamposFaltantes));
        }
        catch (DomainException ex)
        {
            return Result.Failure<ProductoGuardado>(CatalogoErrores.Datos("producto", ex));
        }
    }

    private async Task CargarCatalogosAsync(CancellationToken ct)
    {
        if (_categorias is not null && _marcas is not null) return;

        _categorias = [];
        foreach (var c in await db.Categorias.ToListAsync(ct))
            _categorias.TryAdd((c.CategoriaPadreId, Texto.Clave(c.Nombre)), c);

        _marcas = new Dictionary<string, Marca>(StringComparer.Ordinal);
        foreach (var m in await db.Marcas.ToListAsync(ct))
            _marcas.TryAdd(Texto.Clave(m.Nombre), m);
    }

    private async Task<Guid?> CategoriaAsync(Guid tenantId, string? nombre, string? subcategoria, CancellationToken ct)
    {
        if (nombre is null) return null;
        await CargarCatalogosAsync(ct);

        var principal = ObtenerOCrear(tenantId, nombre, padre: null);
        return subcategoria is null ? principal.Id : ObtenerOCrear(tenantId, subcategoria, principal).Id;
    }

    private Categoria ObtenerOCrear(Guid tenantId, string nombre, Categoria? padre)
    {
        var clave = (padre?.Id, Texto.Clave(nombre));
        if (_categorias!.TryGetValue(clave, out var existente)) return existente;

        var nueva = Categoria.Crear(tenantId, nombre, padre);
        db.Categorias.Add(nueva);
        _categorias[clave] = nueva;
        return nueva;
    }

    private async Task<Guid?> MarcaAsync(Guid tenantId, string? nombre, CancellationToken ct)
    {
        if (nombre is null) return null;
        await CargarCatalogosAsync(ct);

        var clave = Texto.Clave(nombre);
        if (_marcas!.TryGetValue(clave, out var existente)) return existente.Id;

        var nueva = Marca.Crear(tenantId, nombre);
        db.Marcas.Add(nueva);
        _marcas[clave] = nueva;
        return nueva.Id;
    }

    /// <summary>
    /// Después de deshacer una fila, lo creado en memoria (categorías o marcas nuevas) ya no está
    /// en la base: se vuelve a cargar para la fila siguiente.
    /// </summary>
    public void OlvidarCatalogos()
    {
        _categorias = null;
        _marcas = null;
    }
}
