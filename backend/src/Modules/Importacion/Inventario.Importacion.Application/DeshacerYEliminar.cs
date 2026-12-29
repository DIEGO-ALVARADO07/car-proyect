using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Importacion.Application;

/// <summary>Una importación que la empresa eliminó, como la ve el Super Admin.</summary>
/// <param name="SeBorraEn">Desde ese momento la limpieza diaria la borra del todo.</param>
public sealed record ImportacionEliminadaDto(
    Guid Id, Guid EmpresaId, string Empresa, string NombreArchivo, EstadoImportacion Estado, int TotalFilas, int ProductosCreados,
    DateTimeOffset CreadoEn, DateTimeOffset EliminadaEn, string? EliminadaPor, DateTimeOffset SeBorraEn);

/// <param name="Motivo">ventas, solicitudes, compras, conteos, movimientos u otra_importacion.</param>
public sealed record ProductoConservadoDto(Guid Id, string Referencia, string? Nombre, string Motivo);

/// <summary>Lo que pasaría al deshacer, para mostrarlo antes de confirmar.</summary>
/// <param name="Retirar">Productos que se borran del catálogo con su carga inicial.</param>
/// <param name="Editados">De los que se retiran, cuántos cambió alguien a mano: esos cambios se pierden.</param>
/// <param name="Conservar">Productos que se quedan porque ya están en uso.</param>
/// <param name="Actualizados">Productos que ya existían y la importación actualizó: conservan los datos del archivo.</param>
/// <param name="Conservados">Los primeros <see cref="PlanDeshacerHandler.MaxConservados"/>, por referencia.</param>
public sealed record PlanDeshacerDto(
    int Retirar, int Editados, int Conservar, int Actualizados, IReadOnlyList<ProductoConservadoDto> Conservados);

public sealed record ImportacionDeshechaDto(ImportacionDto Importacion, int Retirados, int Conservados);

/// <summary>
/// RF-IMP-14: elimina el archivo y los productos que cargó. Los que ya están en uso se quedan, salvo que se pida
/// borrarlos: entonces quedan inactivos y sin stock, porque las ventas y compras los necesitan. Todo se puede
/// reactivar durante 15 días y luego se borra solo (D-44).
/// </summary>
public sealed class EliminarImportacionHandler(
    IImportacionDbContext db, IUsuarioActual usuario, IUnidadDeTrabajo unidad, TimeProvider clock)
{
    public Task<Result<ProductosEliminados>> HandleAsync(Guid id, bool incluirUsados, CancellationToken ct) =>
        unidad.EjecutarAsync(t => EliminarAsync(id, incluirUsados, t), ct);

    private async Task<Result<ProductosEliminados>> EliminarAsync(Guid id, bool incluirUsados, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ProductosEliminados>(ImportacionErrores.SinUsuario);
        await db.BloquearImportacionAsync(id, ct);
        var importacion = await db.Importaciones.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (importacion is null) return Result.Failure<ProductosEliminados>(ImportacionErrores.NoEncontrada);

        try { importacion.Eliminar(usuarioId, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<ProductosEliminados>(ImportacionErrores.Estado(ex.Message)); }

        // Antes de guardar la marca: la función de la base solo toca importaciones que la empresa todavía ve.
        var productos = await db.EliminarProductosAsync(id, incluirUsados, usuarioId, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success(productos);
    }
}

/// <summary>RF-PLT-18: importaciones que eliminaron las empresas y que todavía se pueden reactivar. Solo Super Admin.</summary>
public sealed class ListarEliminadasHandler(IImportacionDbContext db)
{
    public async Task<Pagina<ImportacionEliminadaDto>> HandleAsync(Guid? empresaId, int? pagina, int? tamano, CancellationToken ct)
    {
        var (numero, tam) = Paginacion.Normalizar(pagina, tamano);
        var consulta = db.Importaciones.IgnoreQueryFilters([QueryFilters.Eliminadas]).AsNoTracking().Where(i => i.EliminadaEn != null);
        if (empresaId is { } empresa) consulta = consulta.Where(i => i.TenantId == empresa);

        var total = await consulta.CountAsync(ct);
        var filas = await consulta.OrderByDescending(i => i.EliminadaEn).ThenBy(i => i.Id)
            .Skip((numero - 1) * tam).Take(tam)
            .Select(i => new
            {
                Importacion = i,
                Empresa = db.Empresas.Where(e => e.Id == i.TenantId).Select(e => e.NombreComercial).FirstOrDefault(),
                Quien = db.Usuarios.Where(u => u.Id == i.EliminadaPor).Select(u => u.Nombre).FirstOrDefault(),
            })
            .ToListAsync(ct);
        return new Pagina<ImportacionEliminadaDto>([.. filas.Select(f => ADto(f.Importacion, f.Empresa, f.Quien))], numero, tam, total);
    }

    private static ImportacionEliminadaDto ADto(ImportacionInventario i, string? empresa, string? quien) => new(
        i.Id, i.TenantId, empresa ?? "", i.NombreArchivo, i.Estado, i.TotalFilas, i.ProductosCreados, i.CreadoEn,
        i.EliminadaEn!.Value, quien, i.EliminadaEn.Value.AddDays(ImportacionInventario.DiasParaReactivar));
}

/// <summary>RF-PLT-18: devuelve a la empresa una importación que eliminó, con sus productos y su stock. Solo Super Admin.</summary>
public sealed class ReactivarImportacionHandler(IImportacionDbContext db, IUsuarioActual usuario, IUnidadDeTrabajo unidad)
{
    public Task<Result<ProductosRestaurados>> HandleAsync(Guid id, CancellationToken ct) => unidad.EjecutarAsync(t => ReactivarAsync(id, t), ct);

    private async Task<Result<ProductosRestaurados>> ReactivarAsync(Guid id, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ProductosRestaurados>(ImportacionErrores.SinUsuario);
        await db.BloquearImportacionAsync(id, ct);
        var importacion = await db.Importaciones.IgnoreQueryFilters([QueryFilters.Eliminadas])
            .FirstOrDefaultAsync(i => i.Id == id && i.EliminadaEn != null, ct);
        if (importacion is null) return Result.Failure<ProductosRestaurados>(ImportacionErrores.NoEliminada);

        var productos = await db.RestaurarProductosAsync(id, usuarioId, ct);
        importacion.Reactivar(productos.SinRestaurar);
        await db.SaveChangesAsync(ct);
        return Result.Success(productos);
    }
}

/// <summary>RF-IMP-15: cuántos productos se retirarían y cuáles se quedan. No cambia nada.</summary>
public sealed class PlanDeshacerHandler(IImportacionDbContext db)
{
    public const int MaxConservados = 50;

    public async Task<Result<PlanDeshacerDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var importacion = await db.Importaciones.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (importacion is null) return Result.Failure<PlanDeshacerDto>(ImportacionErrores.NoEncontrada);
        try { importacion.ValidarDeshacer(); }
        catch (DomainException ex) { return Result.Failure<PlanDeshacerDto>(ImportacionErrores.Estado(ex.Message)); }

        var productos = await db.ProductosCreadosAsync(id, ct);
        var enUso = productos.Where(p => p.Motivo is not null).OrderBy(p => p.Referencia, StringComparer.Ordinal).ToList();
        return Result.Success(new PlanDeshacerDto(
            productos.Count - enUso.Count, productos.Count(p => p.Motivo is null && p.Editado), enUso.Count, importacion.ProductosActualizados,
            [.. enUso.Take(MaxConservados).Select(p => new ProductoConservadoDto(p.ProductoId, p.Referencia, p.Nombre, p.Motivo!))]));
    }
}

/// <summary>
/// RF-IMP-15: retira los productos que creó la importación y que nadie ha usado, con su carga inicial, y deja el
/// archivo otra vez en la vista previa. Se borran de verdad para que la referencia quede libre: sus datos siguen en
/// las filas del archivo, así que confirmarlo otra vez los vuelve a crear.
/// </summary>
public sealed class DeshacerImportacionHandler(IImportacionDbContext db, ValidadorFilas validador, IUnidadDeTrabajo unidad)
{
    public Task<Result<ImportacionDeshechaDto>> HandleAsync(Guid id, CancellationToken ct) => unidad.EjecutarAsync(t => DeshacerAsync(id, t), ct);

    private async Task<Result<ImportacionDeshechaDto>> DeshacerAsync(Guid id, CancellationToken ct)
    {
        await db.BloquearImportacionAsync(id, ct);
        var importacion = await db.Importaciones.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (importacion is null) return Result.Failure<ImportacionDeshechaDto>(ImportacionErrores.NoEncontrada);
        try { importacion.ValidarDeshacer(); }
        catch (DomainException ex) { return Result.Failure<ImportacionDeshechaDto>(ImportacionErrores.Estado(ex.Message)); }

        // Las filas se leen después de retirar: las que siguen con producto son las que se conservaron.
        var retirados = await db.RetirarProductosAsync(id, ct);
        await db.Filas.Where(f => f.ImportacionId == id).LoadAsync(ct);
        importacion.Deshacer();
        var conservados = importacion.Filas.Count(f => f.Procesada);
        await validador.ValidarAsync(importacion, ct);
        await db.SaveChangesAsync(ct);

        var dto = (await ImportacionConsultas.ObtenerAsync(db, id, ct))!;
        return Result.Success(new ImportacionDeshechaDto(dto, retirados, conservados));
    }
}
