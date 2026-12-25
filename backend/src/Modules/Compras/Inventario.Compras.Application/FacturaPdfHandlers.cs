using System.Security.Cryptography;
using Inventario.Compras.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Compras.Application;

/// <param name="ProveedorId">Se elige ANTES de cargar el PDF (RF-COM-08): así la lectura usa las referencias de ese proveedor.</param>
public sealed record CargarFacturaPdfCommand(
    Guid ProveedorId, Guid? SucursalId, Guid? OrdenCompraId, byte[] Contenido, string NombreArchivo);

/// <summary>
/// RF-COM-08, 09, 11 y 12: carga la factura PDF del proveedor el día en que llega la mercancía.
/// Lee número, fecha, total y líneas; cruza cada línea por la referencia que usa ese proveedor (o la
/// propia del producto) y deja la recepción EN REVISIÓN con el PDF guardado. No cambia stock, costos,
/// precios ni calendario hasta que el empleado oprime Guardar (RN-27).
/// </summary>
public sealed class CargarFacturaPdfHandler(
    ServicioRecepciones servicio,
    ILectorPdf lector,
    IAlmacenArchivos almacen,
    ITenantContext tenant,
    IUsuarioActual usuario,
    TimeProvider clock)
{
    public const int MaxBytes = 10 * 1024 * 1024;
    private const string Carpeta = "facturas-proveedor";

    public async Task<Result<RecepcionDto>> HandleAsync(CargarFacturaPdfCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Falla(ComprasErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Falla(ComprasErrores.SinUsuario);
        if (NombreArchivoSubido.Problema(command.NombreArchivo, ".pdf") is { } nombre) return Falla(ComprasErrores.Archivo(nombre));
        if (command.Contenido is null || command.Contenido.Length == 0 || command.Contenido.Length > MaxBytes)
            return Falla(ComprasErrores.Archivo("El archivo está vacío o supera 10 MB."));
        if (!EsPdf(command.Contenido))
            return Falla(ComprasErrores.Archivo("El archivo no es un PDF. Si la factura llegó como foto, guárdela como PDF."));
        var db = servicio.Db;

        var proveedor = await db.Proveedores.FirstOrDefaultAsync(p => p.Id == command.ProveedorId, ct);
        if (proveedor is null) return Falla(ComprasErrores.ProveedorNoEncontrado);
        if (!proveedor.Activo) return Falla(ComprasErrores.ProveedorInactivo);

        OrdenCompra? orden = null;
        if (command.OrdenCompraId is { } ordenId)
        {
            orden = await db.OrdenesCompra.AsNoTracking().Include(o => o.Lineas).FirstOrDefaultAsync(o => o.Id == ordenId, ct);
            if (orden is null) return Falla(ComprasErrores.OrdenNoEncontrada);
            if (orden.ProveedorId != proveedor.Id) return Falla(ComprasErrores.OrdenOtroProveedor);
            if (!orden.AdmiteRecepcion) return Falla(ComprasErrores.OrdenCerrada);
        }

        var sucursal = await ContextoCompras.SucursalAsync(db, command.SucursalId ?? orden?.SucursalId, ct);
        if (sucursal is null) return Falla(ComprasErrores.SucursalNoEncontrada);

        // RN-29: el mismo archivo no se carga dos veces, aunque no se haya podido leer el número.
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(command.Contenido));
        if (await servicio.ArchivoYaCargadoAsync(proveedor.Id, sha256, ct) is { } cargadoEl)
            return Falla(ComprasErrores.ArchivoDuplicado(cargadoEl));

        var texto = lector.Leer(command.Contenido);
        if (!texto.IsSuccess) return Falla(texto.Error!);

        var (refsProveedor, refsPropias) = await ReferenciasAsync(proveedor.Id, ct);
        var leida = InterpreteFactura.Interpretar(texto.Value, refsProveedor, refsPropias);
        var advertencias = leida.Advertencias.ToList();

        var lecturas = leida.Lineas.Take(Recepcion.MaxLineas).ToList();
        if (leida.Lineas.Count > Recepcion.MaxLineas)
            advertencias.Add($"La factura trae {leida.Lineas.Count} líneas; se cargaron las primeras {Recepcion.MaxLineas}.");
        var pedidas = lecturas.Select(l => new LineaRecepcionCommand(
            l.ProductoId, Cantidad(l.Cantidad), l.CostoUnitario, null, l.Referencia, true, l.Descripcion)).ToList();
        var lineas = await servicio.PrepararLineasAsync(proveedor.Id, orden, pedidas, ct);
        if (!lineas.IsSuccess) return Falla(lineas.Error!);

        var hoy = await ContextoCompras.HoyAsync(db, tenantId, clock, ct);
        var archivo = new ArchivoFactura(almacen.NuevaClave(tenantId, Carpeta, ".pdf"), command.NombreArchivo, command.Contenido.Length, sha256);
        Recepcion recepcion;
        try
        {
            // RN-30: la fecha es HOY, el día en que llega y se carga la factura (no la impresa en ella).
            recepcion = Recepcion.CrearDesdeFactura(tenantId, sucursal.Value, proveedor.Id, orden?.Id, hoy,
                new DatosRecepcion(Recortar(leida.Numero, Recepcion.MaxNumeroFactura), leida.Fecha, null, leida.Total),
                lineas.Value, archivo, advertencias, usuarioId, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Falla(ComprasErrores.Datos(ex));
        }

        if (await servicio.FacturaYaCargadaAsync(recepcion, ct)) return Falla(ComprasErrores.FacturaDuplicada(recepcion.NumeroFacturaProveedor!));

        // RF-COM-12: primero el archivo; si la recepción no se puede guardar, el archivo no queda huérfano.
        await almacen.GuardarAsync(archivo.Clave, command.Contenido, ct);
        try
        {
            db.Recepciones.Add(recepcion);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await almacen.EliminarAsync(archivo.Clave, CancellationToken.None);
            throw;
        }
        return Result.Success((await LecturaCompras.RecepcionAsync(db, recepcion.Id, ct))!);
    }

    /// <summary>
    /// Referencias normalizadas → producto (activos o pendientes). Si dos productos comparten la misma
    /// referencia normalizada, esa referencia no se usa (Guid.Empty): el empleado elige en la revisión.
    /// </summary>
    private async Task<(Dictionary<string, Guid> DelProveedor, Dictionary<string, Guid> Propias)> ReferenciasAsync(
        Guid proveedorId, CancellationToken ct)
    {
        var db = servicio.Db;
        var vigentes = db.Productos.Where(p => p.Estado != "inactivo");
        var delProveedor = await db.ProductoProveedores
            .Where(pp => pp.ProveedorId == proveedorId && pp.ReferenciaProveedor != null)
            .Join(vigentes, pp => pp.ProductoId, p => p.Id, (pp, p) => new { pp.ProductoId, Referencia = pp.ReferenciaProveedor! })
            .ToListAsync(ct);
        var propias = await vigentes.Select(p => new { ProductoId = p.Id, p.Referencia }).ToListAsync(ct);

        return (Indice(delProveedor.Select(x => (x.Referencia, x.ProductoId))), Indice(propias.Select(x => (x.Referencia, x.ProductoId))));
    }

    private static Dictionary<string, Guid> Indice(IEnumerable<(string Referencia, Guid ProductoId)> referencias)
    {
        var indice = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var (referencia, productoId) in referencias)
        {
            var clave = InterpreteFactura.Normalizar(referencia);
            if (clave.Length == 0) continue;
            indice[clave] = indice.TryGetValue(clave, out var otro) && otro != productoId ? Guid.Empty : productoId;
        }
        return indice;
    }

    /// <summary>Cantidad no leída = 1 (con advertencia); máximo 3 decimales.</summary>
    private static decimal Cantidad(decimal? leida) =>
        leida is { } c && c > 0 ? Math.Max(0.001m, decimal.Round(c, 3, MidpointRounding.AwayFromZero)) : 1m;

    private static string? Recortar(string? texto, int maximo) => texto is null || texto.Length <= maximo ? texto : texto[..maximo];

    /// <summary>Todo PDF empieza con "%PDF-" (a veces tras unos bytes basura al inicio).</summary>
    private static bool EsPdf(byte[] contenido)
    {
        ReadOnlySpan<byte> firma = "%PDF-"u8;
        return contenido.AsSpan(0, Math.Min(contenido.Length, 1024)).IndexOf(firma) >= 0;
    }

    private static Result<RecepcionDto> Falla(AppError error) => Result.Failure<RecepcionDto>(error);
}

/// <summary>RF-COM-12: el PDF original de la factura, para consultarlo en la revisión o después.</summary>
public sealed class DescargarFacturaPdfHandler(IComprasDbContext db, IAlmacenArchivos almacen)
{
    public async Task<Result<ArchivoDto>> HandleAsync(Guid recepcionId, CancellationToken ct)
    {
        var archivo = await db.Recepciones.AsNoTracking().Where(r => r.Id == recepcionId)
            .Select(r => new { r.ArchivoClave, r.ArchivoNombre }).FirstOrDefaultAsync(ct);
        if (archivo is null) return Result.Failure<ArchivoDto>(ComprasErrores.RecepcionNoEncontrada);
        if (archivo.ArchivoClave is null) return Result.Failure<ArchivoDto>(ComprasErrores.SinArchivo);

        var contenido = await almacen.LeerAsync(archivo.ArchivoClave, ct);
        return contenido is null
            ? Result.Failure<ArchivoDto>(ComprasErrores.SinArchivo)
            : Result.Success(new ArchivoDto(contenido, archivo.ArchivoNombre ?? "factura.pdf"));
    }
}
