using Inventario.Caja.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Caja.Application;

/// <param name="DesdeCaja">true = sale de la caja abierta de quien lo registra (y de su arqueo).</param>
/// <param name="Fecha">Null = hoy en la zona horaria de la empresa.</param>
/// <param name="SucursalId">Sin caja: la sucursal del gasto (null = la principal).</param>
public sealed record GastoNuevo(
    Guid CategoriaGastoId, string? Descripcion, decimal Valor, MetodoPago MetodoPago, DateOnly? Fecha, bool DesdeCaja, Guid? SucursalId);

public sealed record CategoriaGastoDto(Guid Id, string Nombre, bool Activa);

public sealed record GastoDto(
    Guid Id,
    Guid SucursalId,
    Guid CategoriaGastoId,
    string CategoriaNombre,
    Guid? SesionCajaId,
    string Descripcion,
    decimal Valor,
    MetodoPago MetodoPago,
    DateOnly Fecha,
    Guid RegistradoPor,
    string RegistradoPorNombre,
    EstadoGasto Estado,
    DateTimeOffset CreadoEn);

/// <param name="Total">Suma de los gastos que cumplen el filtro (todas las páginas).</param>
public sealed record GastosPaginaDto(List<GastoDto> Items, int Numero, int Tamano, int TotalItems, decimal Total);

public sealed record GastosQuery(
    DateOnly? Desde, DateOnly? Hasta, Guid? CategoriaGastoId, MetodoPago? MetodoPago, int? Pagina, int? Tamano, bool VerTodos,
    bool Exportar = false);

/// <summary>
/// RF-CAJ-05: lo que otros módulos usan para registrar un gasto (el calendario al pagar una
/// obligación). Debe llamarse dentro de la transacción del caso de uso.
/// </summary>
public interface IRegistroGastos
{
    /// <summary>Guarda el gasto y, si sale de la caja, registra la salida en el libro. Devuelve su Id.</summary>
    Task<Result<Guid>> RegistrarAsync(GastoNuevo gasto, CancellationToken ct);

    /// <summary>La categoría con ese nombre; si no existe, la crea (ej. "Compras a proveedores").</summary>
    Task<Guid> CategoriaAsync(string nombre, CancellationToken ct);

    /// <summary>La categoría existe en la empresa y está activa.</summary>
    Task<bool> CategoriaActivaAsync(Guid categoriaId, CancellationToken ct);
}

public static class GastosErrores
{
    public static readonly AppError CategoriaNoEncontrada =
        AppError.NotFound("categoria_gasto.no_encontrada", "La categoría de gasto no existe.");

    public static readonly AppError CategoriaInactiva =
        AppError.Validation("categoria_gasto.inactiva", "La categoría de gasto está inactiva.");

    public static readonly AppError GastoNoEncontrado =
        AppError.NotFound("gasto.no_encontrado", "El gasto no existe.");

    public static AppError CategoriaRepetida(string nombre) =>
        AppError.Conflict("categoria_gasto.nombre_en_uso", $"Ya existe la categoría de gasto '{nombre}'.");

    public static AppError Datos(Exception ex) => AppError.Validation("gasto.datos", ex.Message);
}

internal sealed class RegistroGastos(
    ICajaDbContext db, IRegistroCaja caja, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock) : IRegistroGastos
{
    public const string DocumentoGasto = "gasto";

    public async Task<Result<Guid>> RegistrarAsync(GastoNuevo nuevo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(nuevo);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<Guid>(CajaErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<Guid>(CajaErrores.SinUsuario);

        var categoria = await db.CategoriasGasto.AsNoTracking().FirstOrDefaultAsync(c => c.Id == nuevo.CategoriaGastoId, ct);
        if (categoria is null) return Result.Failure<Guid>(GastosErrores.CategoriaNoEncontrada);
        if (!categoria.Activa) return Result.Failure<Guid>(GastosErrores.CategoriaInactiva);

        SesionAbiertaDto? sesion = null;
        Guid sucursalId;
        if (nuevo.DesdeCaja)
        {
            sesion = await caja.SesionAbiertaDelUsuarioAsync(ct);
            if (sesion is null) return Result.Failure<Guid>(CajaErrores.SinSesion);
            sucursalId = sesion.SucursalId;
        }
        else
        {
            var sucursal = await db.Sucursales
                .Where(s => s.Activa && (nuevo.SucursalId == null ? s.EsPrincipal : s.Id == nuevo.SucursalId))
                .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
            if (sucursal is null) return Result.Failure<Guid>(CajaErrores.SucursalNoEncontrada);
            sucursalId = sucursal.Value;
        }

        var ahora = clock.GetUtcNow();
        var zona = await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.ZonaHoraria).FirstOrDefaultAsync(ct);
        Gasto gasto;
        try
        {
            gasto = Gasto.Registrar(tenantId, sucursalId, categoria.Id, sesion?.Id, nuevo.Descripcion, nuevo.Valor, nuevo.MetodoPago,
                nuevo.Fecha ?? FechaEmpresa.Hoy(ahora, zona), usuarioId, ahora);
        }
        catch (DomainException ex)
        {
            return Result.Failure<Guid>(GastosErrores.Datos(ex));
        }

        db.Gastos.Add(gasto);
        await db.SaveChangesAsync(ct);

        if (sesion is not null)
        {
            var salida = await caja.RegistrarAsync(sesion.Id,
                [new SolicitudMovimientoCaja(TipoMovimientoCaja.Gasto, gasto.MetodoPago, -gasto.Valor, DocumentoGasto, gasto.Id,
                    $"{categoria.Nombre}: {gasto.Descripcion}")], ct);
            if (!salida.IsSuccess) return Result.Failure<Guid>(salida.Error!);
        }
        return Result.Success(gasto.Id);
    }

    public async Task<Guid> CategoriaAsync(string nombre, CancellationToken ct)
    {
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("Las categorías de gasto requieren una empresa.");
        var existente = await db.CategoriasGasto.Where(c => c.Nombre == nombre).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
        if (existente is { } id) return id;

        var categoria = CategoriaGasto.Crear(tenantId, nombre);
        db.CategoriasGasto.Add(categoria);
        await db.SaveChangesAsync(ct);
        return categoria.Id;
    }

    public Task<bool> CategoriaActivaAsync(Guid categoriaId, CancellationToken ct) =>
        db.CategoriasGasto.AnyAsync(c => c.Id == categoriaId && c.Activa, ct);
}

/// <summary>RF-CAJ-06: categorías de gasto; la primera vez se crean las de uso común.</summary>
public sealed class ListarCategoriasGastoHandler(ICajaDbContext db, ITenantContext tenant)
{
    public async Task<Result<List<CategoriaGastoDto>>> HandleAsync(bool soloActivas, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Result.Failure<List<CategoriaGastoDto>>(CajaErrores.SinEmpresa);

        // Las de uso común se crean la primera vez. No basta con "no hay ninguna": una compra a crédito o
        // el Dueño pueden haber creado otra antes (por ejemplo "Compras a proveedores").
        var existentes = await db.CategoriasGasto.Select(c => c.Nombre).ToListAsync(ct);
        var comunes = CategoriaGasto.PorDefecto.Where(n => n != CategoriaGasto.ComprasProveedores).ToList();
        if (!existentes.Any(comunes.Contains))
        {
            foreach (var nombre in CategoriaGasto.PorDefecto.Where(n => !existentes.Contains(n)))
                db.CategoriasGasto.Add(CategoriaGasto.Crear(tenantId, nombre));
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.EsDuplicado()) { /* Otra petición las creó al mismo tiempo: basta con leerlas. */ }
        }

        var categorias = db.CategoriasGasto.AsNoTracking();
        if (soloActivas) categorias = categorias.Where(c => c.Activa);
        return Result.Success(await categorias.OrderBy(c => c.Nombre)
            .Select(c => new CategoriaGastoDto(c.Id, c.Nombre, c.Activa)).ToListAsync(ct));
    }
}

/// <summary>RF-CAJ-06: crea o edita (nombre, activa) una categoría de gasto. El nombre no se repite.</summary>
public sealed class GuardarCategoriaGastoHandler(ICajaDbContext db, ITenantContext tenant)
{
    public async Task<Result<CategoriaGastoDto>> HandleAsync(Guid? id, string? nombre, bool activa, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Result.Failure<CategoriaGastoDto>(CajaErrores.SinEmpresa);

        CategoriaGasto? categoria;
        try
        {
            if (id is { } existenteId)
            {
                categoria = await db.CategoriasGasto.FirstOrDefaultAsync(c => c.Id == existenteId, ct);
                if (categoria is null) return Result.Failure<CategoriaGastoDto>(GastosErrores.CategoriaNoEncontrada);
                categoria.Actualizar(nombre, activa);
            }
            else
            {
                categoria = CategoriaGasto.Crear(tenantId, nombre);
                db.CategoriasGasto.Add(categoria);
            }
        }
        catch (DomainException ex)
        {
            return Result.Failure<CategoriaGastoDto>(GastosErrores.Datos(ex));
        }

        var repetida = await db.CategoriasGasto.AnyAsync(c => c.Id != categoria.Id && c.Nombre == categoria.Nombre, ct);
        if (repetida) return Result.Failure<CategoriaGastoDto>(GastosErrores.CategoriaRepetida(categoria.Nombre));

        await db.SaveChangesAsync(ct);
        return Result.Success(new CategoriaGastoDto(categoria.Id, categoria.Nombre, categoria.Activa));
    }
}

/// <summary>RF-CAJ-05: registra un gasto; si sale de la caja, en la misma transacción que el libro de caja.</summary>
public sealed class RegistrarGastoHandler(ICajaDbContext db, IRegistroGastos registro, IUnidadDeTrabajo unidad)
{
    public Task<Result<GastoDto>> HandleAsync(GastoNuevo nuevo, CancellationToken ct) =>
        unidad.EjecutarAsync(async ct2 =>
        {
            var gasto = await registro.RegistrarAsync(nuevo, ct2);
            return gasto.IsSuccess
                ? Result.Success((await LecturaGastos.GastoAsync(db, gasto.Value, ct2))!)
                : Result.Failure<GastoDto>(gasto.Error!);
        }, ct);
}

/// <summary>Gastos con filtros y su total. El vendedor ve los suyos; quien supervisa cajas, todos.</summary>
public sealed class ListarGastosHandler(ICajaDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<GastosPaginaDto>> HandleAsync(GastosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<GastosPaginaDto>(CajaErrores.SinUsuario);

        var (numero, tamano) = Exportacion.Pagina(query.Pagina, query.Tamano, query.Exportar);
        var gastos = db.Gastos.AsNoTracking().Where(g => g.Estado == EstadoGasto.Registrado);
        if (!query.VerTodos) gastos = gastos.Where(g => g.RegistradoPor == usuarioId);
        if (query.Desde is { } desde) gastos = gastos.Where(g => g.Fecha >= desde);
        if (query.Hasta is { } hasta) gastos = gastos.Where(g => g.Fecha <= hasta);
        if (query.CategoriaGastoId is { } categoriaId) gastos = gastos.Where(g => g.CategoriaGastoId == categoriaId);
        if (query.MetodoPago is { } metodo) gastos = gastos.Where(g => g.MetodoPago == metodo);

        var total = await gastos.CountAsync(ct);
        var suma = await gastos.SumAsync(g => (decimal?)g.Valor, ct) ?? 0;
        var ids = await gastos.OrderByDescending(g => g.Fecha).ThenByDescending(g => g.CreadoEn)
            .Skip((numero - 1) * tamano).Take(tamano).Select(g => g.Id).ToListAsync(ct);
        var items = await LecturaGastos.GastosAsync(db, ids, ct);
        return Result.Success(new GastosPaginaDto(items, numero, tamano, total, suma));
    }
}

public sealed class ObtenerGastoHandler(ICajaDbContext db, IUsuarioActual usuario)
{
    public async Task<Result<GastoDto>> HandleAsync(Guid id, bool verTodos, CancellationToken ct)
    {
        var gasto = await LecturaGastos.GastoAsync(db, id, ct);
        return gasto is null || (!verTodos && gasto.RegistradoPor != usuario.UsuarioId)
            ? Result.Failure<GastoDto>(GastosErrores.GastoNoEncontrado)
            : Result.Success(gasto);
    }
}

internal static class LecturaGastos
{
    public static async Task<GastoDto?> GastoAsync(ICajaDbContext db, Guid id, CancellationToken ct) =>
        (await GastosAsync(db, [id], ct)).FirstOrDefault();

    /// <summary>Los gastos en el orden de los ids recibidos.</summary>
    public static async Task<List<GastoDto>> GastosAsync(ICajaDbContext db, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var lista = ids.ToList();
        var filas = await db.Gastos.AsNoTracking().Where(g => lista.Contains(g.Id))
            .Select(g => new GastoDto(
                g.Id, g.SucursalId, g.CategoriaGastoId,
                db.CategoriasGasto.Where(c => c.Id == g.CategoriaGastoId).Select(c => c.Nombre).FirstOrDefault() ?? "",
                g.SesionCajaId, g.Descripcion, g.Valor, g.MetodoPago, g.Fecha, g.RegistradoPor,
                db.Usuarios.Where(u => u.Id == g.RegistradoPor).Select(u => u.Nombre).FirstOrDefault() ?? "",
                g.Estado, g.CreadoEn))
            .ToListAsync(ct);
        return [.. filas.OrderBy(g => lista.IndexOf(g.Id))];
    }
}
